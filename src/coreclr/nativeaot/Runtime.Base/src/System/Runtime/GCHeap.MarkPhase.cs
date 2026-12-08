// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

using Internal.Runtime;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct MarkPhaseHeapView
        {
            internal byte*** MarkStackArray;
            internal int* MarkStackBusy;
            internal nuint* MarkStackArrayLength;
            internal ushort NumaNode;
            internal byte** GcLow;
            internal byte** GcHigh;
            internal byte** MinOverflowAddress;
            internal byte** MaxOverflowAddress;
            internal byte*** MarkListIndex;
            internal byte*** MarkListEnd;
            internal nuint** SurvivedPerRegion;
            internal nuint* PromotedBytes;
            internal byte** MarkQueueSlots;
            internal nuint* MarkQueueCurrentSlotIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct MarkPhaseView
        {
            internal MarkPhaseHeapView* Heaps;
            internal int HeapCount;
            internal int CurrentHeapNumber;
            internal int SnoopLevelCount;
            internal int PartialReferenceCount;
            internal int PartialSizeThreshold;
            internal int CondemnedGeneration;
            internal int MaxGeneration;
            internal int UsesRegions;
            internal int RegionGenerationMask;
            internal int SegmentShift;
            internal int MarkQueueSlotCount;
            internal int GcConfigDriven;
            internal byte* LowestAddress;
            internal byte* HighestAddress;
            internal byte* RegionGenerationMap;
            internal void* SegmentMappingTable;
            internal nint* HeapIdentityKeys;
            internal int* HeapIdentityIndexes;
            internal int HeapIdentityLookupCapacity;
            internal int MarkStackElementSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private unsafe struct MarkPhaseSegmentMappingView
        {
            internal byte* Boundary;
            internal nint Heap0;
            internal nint Heap1;
            internal nint Segment0;
            internal nint Segment1;
        }

        [RuntimeExport("RhpGCHeapMarkPhase")]
        internal static unsafe void RhpGCHeapMarkPhase(MarkPhaseView* view)
        {
            Debug.Assert(view is not null);
            Debug.Assert(view->Heaps is not null);
            Debug.Assert(view->HeapCount > 0);
            Debug.Assert((uint)view->CurrentHeapNumber < (uint)view->HeapCount);

            MarkPhaseHeapView* heap = &view->Heaps[view->CurrentHeapNumber];
            MarkSteal(view, heap);
            DrainMarkQueue(view, heap);
        }

        private static unsafe void MarkSteal(MarkPhaseView* view, MarkPhaseHeapView* currentHeap)
        {
            Volatile.Write(ref *currentHeap->MarkStackBusy, 0);
            byte** ownMarkStack = (byte**)*currentHeap->MarkStackArray;
            for (int i = 0; i < view->SnoopLevelCount; i++)
            {
                Volatile.Write(ref ((nint*)ownMarkStack)[i], (nint)0);
            }

            int buddyHeapNumber = FindNextBuddyHeap(view, view->CurrentHeapNumber, view->CurrentHeapNumber);
            int idleLoopCount = 0;
            int firstNotReadyLevel = 0;

            while (true)
            {
                MarkPhaseHeapView* victimHeap = &view->Heaps[buddyHeapNumber];
                int level = firstNotReadyLevel;
                firstNotReadyLevel = 0;

                while (Volatile.Read(ref *victimHeap->MarkStackBusy) >= 1 && level < view->SnoopLevelCount - 1)
                {
                    idleLoopCount = 0;
                    byte* objectAddress = ReadMarkStack(victimHeap, level);
                    byte* start = objectAddress;

                    if (IsReference(objectAddress))
                    {
                        Volatile.Write(ref *currentHeap->MarkStackBusy, 1);

                        bool success = true;
                        byte* next = ReadMarkStack(victimHeap, level + 1);
                        if (IsReference(next))
                        {
                            if ((nuint)objectAddress > 4 && !IsPartialObject(objectAddress))
                            {
                                success = CompareExchangeMarkStack(victimHeap, level, objectAddress, (byte*)4);
                            }
                            else
                            {
                                level++;
                                success = false;
                            }
                        }
                        else if (IsStolen(next))
                        {
                            success = false;
                            level += 2;
                        }
                        else
                        {
                            Debug.Assert(IsPartial(next));
                            start = ReferenceFromSlot(next);
                            objectAddress = ReferenceFromSlot(ReadMarkStack(victimHeap, level));
                            if (objectAddress is not null && start is not null)
                            {
                                success = CompareExchangeMarkStack(victimHeap, level + 1, next, (byte*)2);
                            }
                            else
                            {
                                if (firstNotReadyLevel == 0)
                                {
                                    firstNotReadyLevel = level;
                                }
                                level += 2;
                                success = false;
                            }
                        }

                        if (success)
                        {
                            MarkObjectSimple1(view, currentHeap, objectAddress, start);
                            Volatile.Write(ref *currentHeap->MarkStackBusy, 0);

                            for (int i = 0; i < view->SnoopLevelCount; i++)
                            {
                                nint* slot = (nint*)ownMarkStack + i;
                                if (Volatile.Read(ref *slot) != 0)
                                {
                                    Volatile.Write(ref *slot, (nint)0);
                                }
                            }

                            level = 0;
                        }

                        Volatile.Write(ref *currentHeap->MarkStackBusy, 0);
                    }
                    else
                    {
                        level++;
                    }
                }

                if (firstNotReadyLevel != 0 && Volatile.Read(ref *victimHeap->MarkStackBusy) != 0)
                {
                    continue;
                }

                if (Volatile.Read(ref *victimHeap->MarkStackBusy) == 0)
                {
                    firstNotReadyLevel = 0;
                    idleLoopCount++;

                    if (idleLoopCount % 6 == 1)
                    {
                        InternalCalls.RhpGCHeapSleepForGcNoTransition(1);
                    }

                    int freeCount = 1;
                    for (int heapNumber = (view->CurrentHeapNumber + 1) % view->HeapCount;
                         heapNumber != view->CurrentHeapNumber;)
                    {
                        MarkPhaseHeapView* otherHeap = &view->Heaps[heapNumber];
                        if (Volatile.Read(ref *otherHeap->MarkStackBusy) == 0)
                        {
                            freeCount++;
                        }
                        else if (SameNumaNode(currentHeap, otherHeap) || idleLoopCount % 1000 == 999)
                        {
                            buddyHeapNumber = heapNumber;
                            break;
                        }

                        heapNumber = (heapNumber + 1) % view->HeapCount;
                        InternalCalls.RhpGCHeapYieldProcessor();
                    }

                    if (freeCount == view->HeapCount)
                    {
                        break;
                    }
                }
            }
        }

        private static unsafe int FindNextBuddyHeap(MarkPhaseView* view, int thisHeapNumber, int currentBuddy)
        {
            int heapNumber = (currentBuddy + 1) % view->HeapCount;
            while (heapNumber != currentBuddy)
            {
                if (thisHeapNumber != heapNumber && SameNumaNode(&view->Heaps[thisHeapNumber], &view->Heaps[heapNumber]))
                {
                    return heapNumber;
                }

                heapNumber = (heapNumber + 1) % view->HeapCount;
            }

            return currentBuddy;
        }

        private static unsafe bool SameNumaNode(MarkPhaseHeapView* firstHeap, MarkPhaseHeapView* secondHeap)
        {
            return firstHeap->NumaNode == secondHeap->NumaNode;
        }

        private static unsafe byte* ReadMarkStack(MarkPhaseHeapView* heap, int index)
        {
            byte** markStack = (byte**)*heap->MarkStackArray;
            return (byte*)Volatile.Read(ref ((nint*)markStack)[index]);
        }

        private static unsafe bool CompareExchangeMarkStack(MarkPhaseHeapView* heap, int index, byte* expected, byte* value)
        {
            byte** markStack = (byte**)*heap->MarkStackArray;
            ref nint slot = ref ((nint*)markStack)[index];
            return Interlocked.CompareExchange(ref slot, (nint)value, (nint)expected) == (nint)expected;
        }

        private static unsafe bool IsStolen(byte* reference) => ((nuint)reference & 3) == 2;

        private static unsafe bool IsPartial(byte* reference) => ((nuint)reference & 3) == 1;

        private static unsafe bool IsPartialObject(byte* reference) => ((nuint)reference & 3) == 3;

        private static unsafe bool IsReference(byte* reference) => !IsStolen(reference) && !IsPartial(reference);

        private static unsafe byte* ReferenceFromSlot(byte* reference) => (byte*)((nuint)reference & ~(nuint)3);

        private static unsafe void MarkObjectSimple1(
            MarkPhaseView* view,
            MarkPhaseHeapView* heap,
            byte* objectAddress,
            byte* start)
        {
            byte** markStack = (byte**)*heap->MarkStackArray;
            byte** markStackTop = markStack;
            // The GC reuses its native mark records as a stack of pointer slots.
            byte** markStackLimit = (byte**)((byte*)markStack + *heap->MarkStackArrayLength * (nuint)view->MarkStackElementSize);
            byte** markStackBase = markStackTop;
            byte* currentObject = objectAddress;

            while (true)
            {
                if (currentObject is not null && (nuint)currentObject != 4)
                {
                    if (IsStolen(currentObject))
                    {
                        markStackTop--;
                        goto NextLevel;
                    }

                    nuint objectSize = 0;
                    if (!IsPartial(currentObject))
                    {
                        objectSize = GetObjectSize(currentObject);
                    }

                    if (!IsPartial(currentObject) && objectSize < (nuint)view->PartialSizeThreshold * (nuint)sizeof(nuint))
                    {
                        bool overflow = false;
                        if (markStackTop + (long)(objectSize / (nuint)sizeof(nuint)) >= markStackLimit - 1)
                        {
                            nuint pointerCount = GetPointerCount(currentObject, objectSize);
                            if (markStackTop + (long)pointerCount >= markStackLimit - 1)
                            {
                                overflow = true;
                            }
                        }

                        if (!overflow)
                        {
                            MethodTable* methodTable = GetMethodTable(currentObject);
                            GCDescSlotEnumerator slots = default;
                            slots.Initialize(
                                methodTable,
                                currentObject,
                                objectSize,
                                null,
                                useStartAddress: false,
                                (byte*)((nuint)currentObject + objectSize - (nuint)sizeof(nuint)));

                            while (slots.MoveNext())
                            {
                                byte* newlyMarked = QueueMark(view, heap, *slots.Current);
                                if (newlyMarked is not null)
                                {
                                    AddToPromotedBytes(view, heap, newlyMarked, GetObjectSize(newlyMarked));
                                    if (ContainsGCPointers(newlyMarked))
                                    {
                                        *markStackTop++ = newlyMarked;
                                    }
                                }
                            }
                        }
                        else
                        {
                            RecordMarkStackOverflow(heap, currentObject);
                        }
                    }
                    else
                    {
                        if (IsPartial(currentObject))
                        {
                            start = ReferenceFromSlot(currentObject);
                            currentObject = ReferenceFromSlot(*--markStackTop);
                        }
                        else if (!ContainsGCPointers(currentObject))
                        {
                            goto NextLevel;
                        }

                        objectSize = GetObjectSize(currentObject);
                        if (markStackTop + view->PartialReferenceCount + 2 >= markStackLimit)
                        {
                            RecordMarkStackOverflow(heap, currentObject);
                        }
                        else
                        {
                            byte** place = ++markStackTop;
                            markStackTop++;
                            place[-1] = null;
                            place[0] = (byte*)1;

                            int referencesUntilPartial = view->PartialReferenceCount;
                            byte* referenceToContinue = null;
                            MethodTable* methodTable = GetMethodTable(currentObject);
                            GCDescSlotEnumerator slots = default;
                            slots.Initialize(
                                methodTable,
                                currentObject,
                                objectSize,
                                start,
                                useStartAddress: true,
                                (byte*)((nuint)currentObject + objectSize - (nuint)sizeof(nuint)));

                            while (slots.MoveNext())
                            {
                                byte* newlyMarked = QueueMark(view, heap, *slots.Current);
                                if (newlyMarked is not null)
                                {
                                    AddToPromotedBytes(view, heap, newlyMarked, GetObjectSize(newlyMarked));
                                    if (ContainsGCPointers(newlyMarked))
                                    {
                                        *markStackTop++ = newlyMarked;
                                        if (--referencesUntilPartial == 0)
                                        {
                                            referenceToContinue = (byte*)((nuint)(slots.Current + 1) | 1);
                                            break;
                                        }
                                    }
                                }
                            }

                            place[-1] = null;
                            place[0] = null;
                            if (referenceToContinue is not null)
                            {
                                place[-1] = (byte*)((nuint)currentObject | 3);
                                place[0] = referenceToContinue;
                            }
                        }
                    }
                }

            NextLevel:
                if (markStackBase != markStackTop)
                {
                    currentObject = *--markStackTop;
                    start = currentObject;
                }
                else
                {
                    break;
                }
            }

        }

        private static unsafe nuint GetPointerCount(byte* objectAddress, nuint objectSize)
        {
            GCDescSlotEnumerator slots = default;
            slots.Initialize(
                GetMethodTable(objectAddress),
                objectAddress,
                objectSize,
                null,
                useStartAddress: false,
                (byte*)((nuint)objectAddress + objectSize - (nuint)sizeof(nuint)));

            nuint pointerCount = 0;
            while (slots.MoveNext())
            {
                pointerCount++;
            }

            return pointerCount;
        }

        private static unsafe MethodTable* GetMethodTable(byte* objectAddress)
        {
            nuint specialHeaderBits = sizeof(nuint) == sizeof(ulong) ? 7u : 3u;
            return (MethodTable*)(*(nuint*)objectAddress & ~specialHeaderBits);
        }

        private static unsafe nuint GetObjectSize(byte* objectAddress)
        {
            MethodTable* methodTable = GetMethodTable(objectAddress);
            nuint size = methodTable->BaseSize;
            if (methodTable->HasComponentSize)
            {
                uint componentCount = *(uint*)(objectAddress + sizeof(nuint));
                size = unchecked(size + (nuint)componentCount * methodTable->ComponentSize);
            }

            return size;
        }

        private static unsafe bool ContainsGCPointers(byte* objectAddress) => GetMethodTable(objectAddress)->ContainsGCPointers;

        private static unsafe byte* QueueMark(MarkPhaseView* view, MarkPhaseHeapView* heap, byte* objectAddress)
        {
            if (objectAddress is null)
            {
                return null;
            }

            if (view->UsesRegions != 0)
            {
                if (objectAddress < view->LowestAddress || objectAddress >= view->HighestAddress)
                {
                    return null;
                }

                if (view->CondemnedGeneration != view->MaxGeneration)
                {
                    int regionGeneration = view->RegionGenerationMap[(nuint)objectAddress >> view->SegmentShift] & view->RegionGenerationMask;
                    if (regionGeneration > view->CondemnedGeneration)
                    {
                        return null;
                    }
                }
            }
            else
            {
                if (view->HeapCount == 1)
                {
                    if (!IsInHeapRange(heap, objectAddress))
                    {
                        return null;
                    }
                }
                else if (objectAddress < view->LowestAddress || objectAddress >= view->HighestAddress)
                {
                    return null;
                }
                else
                {
                    int ownerHeapNumber = FindHeapForObject(view, objectAddress);
                    if (ownerHeapNumber < 0 || !IsInHeapRange(&view->Heaps[ownerHeapNumber], objectAddress))
                    {
                        return null;
                    }
                }
            }

            if (view->MarkQueueSlotCount > 0)
            {
                nuint slotIndex = *heap->MarkQueueCurrentSlotIndex;
                byte* oldObject = heap->MarkQueueSlots[slotIndex];
                heap->MarkQueueSlots[slotIndex] = objectAddress;
                slotIndex = (slotIndex + 1) % (nuint)view->MarkQueueSlotCount;
                *heap->MarkQueueCurrentSlotIndex = slotIndex;
                if (oldObject is null)
                {
                    return null;
                }

                objectAddress = oldObject;
            }

            nuint* methodTableWord = (nuint*)objectAddress;
            if ((*methodTableWord & 1) != 0)
            {
                return null;
            }

            *methodTableWord |= 1;
            return objectAddress;
        }

        private static unsafe bool IsInHeapRange(MarkPhaseHeapView* heap, byte* objectAddress)
        {
            return objectAddress >= *heap->GcLow && objectAddress < *heap->GcHigh;
        }

        private static unsafe int FindHeapForObject(MarkPhaseView* view, byte* objectAddress)
        {
            MarkPhaseSegmentMappingView* mapping = (MarkPhaseSegmentMappingView*)view->SegmentMappingTable;
            mapping += (nint)((nuint)objectAddress >> view->SegmentShift);
            nint heapIdentity = (nuint)objectAddress > (nuint)mapping->Boundary ? mapping->Heap1 : mapping->Heap0;
            if (heapIdentity == 0)
            {
                return -1;
            }

            int mask = view->HeapIdentityLookupCapacity - 1;
            int index = (int)(((nuint)heapIdentity >> 3 ^ (nuint)heapIdentity >> 13) & (nuint)mask);
            while (view->HeapIdentityKeys[index] != 0)
            {
                if (view->HeapIdentityKeys[index] == heapIdentity)
                {
                    return view->HeapIdentityIndexes[index];
                }

                index = (index + 1) & mask;
            }

            return -1;
        }

        private static unsafe void AddToPromotedBytes(
            MarkPhaseView* view,
            MarkPhaseHeapView* heap,
            byte* objectAddress,
            nuint objectSize)
        {
            if (heap->SurvivedPerRegion is not null && *heap->SurvivedPerRegion is not null)
            {
                nuint regionIndex = ((nuint)objectAddress >> view->SegmentShift) - ((nuint)view->LowestAddress >> view->SegmentShift);
                (*heap->SurvivedPerRegion)[regionIndex] += objectSize;
            }

            if (heap->PromotedBytes is not null)
            {
                *heap->PromotedBytes += objectSize;
            }
        }

        private static unsafe void RecordMarkStackOverflow(MarkPhaseHeapView* heap, byte* objectAddress)
        {
            if (objectAddress < *heap->MinOverflowAddress)
            {
                *heap->MinOverflowAddress = objectAddress;
            }

            if (objectAddress > *heap->MaxOverflowAddress)
            {
                *heap->MaxOverflowAddress = objectAddress;
            }
        }

        private static unsafe void DrainMarkQueue(MarkPhaseView* view, MarkPhaseHeapView* heap)
        {
            byte* objectAddress;
            while ((objectAddress = GetNextMarked(view, heap)) is not null)
            {
                UpdateMarkList(view, heap, objectAddress);
                nuint objectSize = GetObjectSize(objectAddress);
                AddToPromotedBytes(view, heap, objectAddress, objectSize);

                if (ContainsGCPointers(objectAddress))
                {
                    GCDescSlotEnumerator slots = default;
                    slots.Initialize(
                        GetMethodTable(objectAddress),
                        objectAddress,
                        objectSize,
                        null,
                        useStartAddress: false,
                        (byte*)((nuint)objectAddress + objectSize - (nuint)sizeof(nuint)));

                    while (slots.MoveNext())
                    {
                        byte* newlyMarked = QueueMark(view, heap, *slots.Current);
                        if (newlyMarked is not null)
                        {
                            UpdateMarkList(view, heap, newlyMarked);
                            AddToPromotedBytes(view, heap, newlyMarked, GetObjectSize(newlyMarked));
                            if (ContainsGCPointers(newlyMarked))
                            {
                                MarkObjectSimple1(view, heap, newlyMarked, newlyMarked);
                            }
                        }
                    }
                }
            }
        }

        private static unsafe byte* GetNextMarked(MarkPhaseView* view, MarkPhaseHeapView* heap)
        {
            if (view->MarkQueueSlotCount == 0)
            {
                return null;
            }

            nuint slotIndex = *heap->MarkQueueCurrentSlotIndex;
            for (int emptySlotCount = 0; emptySlotCount < view->MarkQueueSlotCount; emptySlotCount++)
            {
                byte* objectAddress = heap->MarkQueueSlots[slotIndex];
                heap->MarkQueueSlots[slotIndex] = null;
                slotIndex = (slotIndex + 1) % (nuint)view->MarkQueueSlotCount;
                if (objectAddress is not null)
                {
                    nuint* methodTableWord = (nuint*)objectAddress;
                    if ((*methodTableWord & 1) == 0)
                    {
                        *methodTableWord |= 1;
                        *heap->MarkQueueCurrentSlotIndex = slotIndex;
                        return objectAddress;
                    }
                }
            }

            return null;
        }

        private static unsafe void UpdateMarkList(MarkPhaseView* view, MarkPhaseHeapView* heap, byte* objectAddress)
        {
            byte** markListIndex = *heap->MarkListIndex;
            byte** markListEnd = *heap->MarkListEnd;
            if (markListIndex <= markListEnd)
            {
                *markListIndex = objectAddress;
                *heap->MarkListIndex = markListIndex + 1;
            }
            else if (view->GcConfigDriven != 0)
            {
                *heap->MarkListIndex = markListIndex + 1;
            }
        }
    }
}
