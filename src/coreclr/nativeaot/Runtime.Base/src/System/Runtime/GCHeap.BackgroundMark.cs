// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

using Internal.Runtime;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // The marking loop of the background GC, corresponding to background_mark_simple and its callers in
    // background.cpp.
    //
    // The background GC thread runs concurrently with the mutators, and foreground GCs can happen while it is
    // marking. They only happen while the thread is in AllowForegroundGC though: GC threads are neither hijacked
    // nor are their stacks scanned. A foreground GC relocates what is in the mark list and in the mark stack below
    // the top that is stored in the heap, but nothing else, so the address of an object that a foreground GC can
    // move must not be used across a call to AllowForegroundGC.
    internal static partial class RuntimeExports
    {
        private const nuint HeapSegmentFlagsOverflow = 1024;

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct BackgroundMarkView
        {
            internal byte* Heap;
            // Growing the card table replaces the mark array, which can happen during a foreground GC.
            internal uint** MarkArray;
            internal byte*** MarkStackArray;
            internal nuint* MarkStackArrayLength;
            internal byte*** MarkStackTop;
            internal byte*** MarkList;
            internal nuint* MarkListIndex;
            internal nuint* PromotedBytes;
            internal nuint* OverflowCount;
            internal int* Overflow;
            internal int* SuspensionPending;
            internal byte* SavedLowestAddress;
            internal byte* SavedHighestAddress;
            internal byte* LowestAddress;
            internal byte* HighestAddress;
            internal byte* FirstHeap;
            internal byte* SegmentMappingTable;
            internal nuint SegmentMappingEntrySize;
            internal nuint OffsetRegionHeap;
            internal nuint OffsetHeapSavedLowestAddress;
            internal nuint OffsetHeapSavedHighestAddress;
            internal nuint FreeObjectMethodTable;
            internal nuint UnusedArrayBaseSize;
            internal int SegmentShift;
            internal int PartialReferenceCount;
            internal int PartialSizeThreshold;
            internal int MultipleHeaps;
        }

        // background_mark_simple. This differs from the foreground GC because it can't keep pointers to the
        // inside of an object while marking through others. It assumes that the object is in the range of the
        // background GC.
        [RuntimeExport("RhpGCHeapBackgroundMarkSimple")]
        internal static unsafe void RhpGCHeapBackgroundMarkSimple(BackgroundMarkView* view, byte* objectAddress)
        {
            if (BackgroundMark1(view, objectAddress))
            {
                *view->PromotedBytes += GetObjectSize(objectAddress);
                if (ContainsGCPointers(objectAddress))
                {
                    BackgroundMarkSimple1(view, objectAddress);
                }
            }

            AllowForegroundGC(view);
        }

        // background_drain_mark_list
        [RuntimeExport("RhpGCHeapBackgroundDrainMarkList")]
        internal static unsafe void RhpGCHeapBackgroundDrainMarkList(BackgroundMarkView* view)
        {
            while (*view->MarkListIndex != 0)
            {
                nuint currentIndex = *view->MarkListIndex - 1;
                BackgroundMarkObject(view, (*view->MarkList)[currentIndex]);
                (*view->MarkListIndex)--;
            }
        }

        // The part of background_process_mark_overflow_internal that handles one generation. Marks through all
        // the marked objects in the regions of the list in which the mark stack overflowed, and returns how many
        // there were. allocLock is only needed for the UOH generations while the mutators are running.
        [RuntimeExport("RhpGCHeapBackgroundProcessOverflow")]
        internal static unsafe nuint RhpGCHeapBackgroundProcessOverflow(
            BackgroundMarkView* view,
            HeapSegmentPrefix* firstRegion,
            ExclusiveSyncView* allocLock,
            int alignmentConstant,
            int concurrent)
        {
            Debug.Assert(firstRegion is not null);
            nuint markedObjectCount = 0;
            for (HeapSegmentPrefix* region = HeapSegmentInRange(firstRegion);
                region is not null;
                region = HeapSegmentNextInRange(region))
            {
                if ((region->Flags & HeapSegmentFlagsOverflow) == 0)
                {
                    continue;
                }

                region->Flags &= ~HeapSegmentFlagsOverflow;
                byte* maxAddress = region->Allocated;
                byte* objectAddress = region->Mem;
                while (objectAddress < region->Allocated && objectAddress <= maxAddress)
                {
                    nuint size;
                    if (allocLock is not null)
                    {
                        BgcMarkSet(allocLock, objectAddress);
                        size = GetUohObjectSize(view, objectAddress);
                    }
                    else
                    {
                        size = GetObjectSize(objectAddress);
                    }

                    if (BackgroundObjectMarked(view, objectAddress) && ContainsGCPointers(objectAddress))
                    {
                        markedObjectCount++;
                        GCDescSlotEnumerator slots = default;
                        slots.Initialize(
                            GetMethodTable(objectAddress),
                            objectAddress,
                            size,
                            null,
                            useStartAddress: false,
                            objectAddress + (nint)size - sizeof(nuint));
                        while (slots.MoveNext())
                        {
                            BackgroundMarkObject(view, *slots.Current);
                        }
                    }

                    if (allocLock is not null)
                    {
                        BgcMarkDone(allocLock);
                    }

                    objectAddress += (nint)AlignObjectSize(size, (nuint)alignmentConstant);
                    if (concurrent != 0)
                    {
                        AllowForegroundGC(view);
                    }
                }
            }

            return markedObjectCount;
        }

        private static unsafe void BackgroundMarkObject(BackgroundMarkView* view, byte* objectAddress)
        {
            if (objectAddress >= view->SavedLowestAddress && objectAddress < view->SavedHighestAddress)
            {
                RhpGCHeapBackgroundMarkSimple(view, objectAddress);
            }
        }

        private static unsafe void BackgroundMarkSimple1(BackgroundMarkView* view, byte* currentObject)
        {
            byte** markStack = *view->MarkStackArray;
            byte** markStackLimit = markStack + (nint)(*view->MarkStackArrayLength);

            // A foreground GC reads the top from the heap, and it has to be current when that happens. No
            // foreground GC happens until the end of an iteration.
            byte** markStackTop = markStack;

            while (true)
            {
                if (currentObject is not null)
                {
                    nuint size;
                    if (((nuint)currentObject & 1) == 0 &&
                        (size = GetObjectSize(currentObject)) < (nuint)view->PartialSizeThreshold * (nuint)sizeof(nuint))
                    {
                        if (markStackTop + (nint)(size / (nuint)sizeof(nuint)) >= markStackLimit - 1 &&
                            markStackTop + (nint)GetPointerCount(currentObject, size) >= markStackLimit - 1)
                        {
                            RecordBackgroundOverflow(view, currentObject);
                        }
                        else
                        {
                            GCDescSlotEnumerator slots = default;
                            slots.Initialize(
                                GetMethodTable(currentObject),
                                currentObject,
                                size,
                                null,
                                useStartAddress: false,
                                currentObject + (nint)size - sizeof(nuint));
                            while (slots.MoveNext())
                            {
                                byte* child = *slots.Current;
                                if (BackgroundMark(view, child))
                                {
                                    *view->PromotedBytes += GetObjectSize(child);
                                    if (ContainsGCPointers(child))
                                    {
                                        *markStackTop++ = child;
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        byte* start = currentObject;
                        if (((nuint)currentObject & 1) != 0)
                        {
                            currentObject = (byte*)((nuint)currentObject & ~(nuint)1);
                            start = *--markStackTop;
                        }

                        if (markStackTop + (view->PartialReferenceCount + 2) >= markStackLimit)
                        {
                            RecordBackgroundOverflow(view, currentObject);
                        }
                        else
                        {
                            // Push the object and the position in it.
                            byte** place = markStackTop;
                            markStackTop += 2;
                            place[0] = start;
                            place[1] = (byte*)((nuint)currentObject | 1);

                            int pushedReferencesLeft = view->PartialReferenceCount;
                            int processedReferencesLeft = pushedReferencesLeft * 16;
                            bool finished = true;

                            size = GetObjectSize(currentObject);
                            GCDescSlotEnumerator slots = default;
                            slots.Initialize(
                                GetMethodTable(currentObject),
                                currentObject,
                                size,
                                start,
                                useStartAddress: true,
                                currentObject + (nint)size - sizeof(nuint));
                            while (slots.MoveNext())
                            {
                                byte* child = *slots.Current;
                                bool pushedEnough = false;
                                if (BackgroundMark(view, child))
                                {
                                    *view->PromotedBytes += GetObjectSize(child);
                                    if (ContainsGCPointers(child))
                                    {
                                        *markStackTop++ = child;
                                        pushedEnough = --pushedReferencesLeft == 0;
                                    }
                                }

                                // Stopping after a number of processed references gives a foreground GC a chance
                                // to run.
                                if (pushedEnough || --processedReferencesLeft == 0)
                                {
                                    place[0] = (byte*)(slots.Current + 1);
                                    finished = false;
                                    break;
                                }
                            }

                            if (finished)
                            {
                                place[0] = null;
                                place[1] = null;
                            }
                        }
                    }
                }

                *view->MarkStackTop = markStackTop;
                AllowForegroundGC(view);

                if (markStackTop == markStack)
                {
                    break;
                }

                currentObject = *--markStackTop;
            }

            Debug.Assert(*view->MarkStackTop == markStack);
        }

        private static unsafe void RecordBackgroundOverflow(BackgroundMarkView* view, byte* objectAddress)
        {
            (*view->OverflowCount)++;

            HeapSegmentPrefix* region = GetRegionInfoForAddress(
                view->SegmentMappingTable, view->SegmentMappingEntrySize, view->SegmentShift, objectAddress);
            region->Flags |= HeapSegmentFlagsOverflow;
            *view->Overflow = 1;
        }

        // background_mark
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe bool BackgroundMark(BackgroundMarkView* view, byte* objectAddress)
        {
            if (objectAddress >= view->SavedLowestAddress && objectAddress < view->SavedHighestAddress)
            {
                return BackgroundMark1(view, objectAddress);
            }

            return view->MultipleHeaps != 0 &&
                objectAddress is not null &&
                IsInBackgroundRangeOfOwner(view, objectAddress) &&
                BackgroundMark1(view, objectAddress);
        }

        private static unsafe bool IsInBackgroundRangeOfOwner(BackgroundMarkView* view, byte* objectAddress)
        {
            // Like in heap_of, what is outside of the GC heap, for example an object in a frozen segment, counts as
            // being on the first heap.
            byte* heap = null;
            if (objectAddress >= view->LowestAddress && objectAddress < view->HighestAddress)
            {
                byte* entry = view->SegmentMappingTable +
                    (nint)(((nuint)objectAddress >> view->SegmentShift) * view->SegmentMappingEntrySize);
                heap = *(byte**)(entry + (nint)view->OffsetRegionHeap);
            }

            if (heap is null)
            {
                heap = view->FirstHeap;
            }

            return objectAddress >= *(byte**)(heap + (nint)view->OffsetHeapSavedLowestAddress) &&
                objectAddress < *(byte**)(heap + (nint)view->OffsetHeapSavedHighestAddress);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe bool BackgroundMark1(BackgroundMarkView* view, byte* objectAddress)
        {
            nuint bit = PlanMarkBitOf(objectAddress);
            uint* word = *view->MarkArray + (nint)(bit / 32);
            uint mask = 1u << (int)(bit % 32);
            if ((*word & mask) != 0)
            {
                return false;
            }

            if (view->MultipleHeaps == 0)
            {
                *word |= mask;
            }
            else
            {
                // Other background GC threads can set the bits of other objects in the same word. If one of them
                // is marking this object at the same time both go through it, like in the native GC.
                uint current = *word;
                while (true)
                {
                    uint previous = (uint)Interlocked.CompareExchange(
                        ref *(int*)word, (int)(current | mask), (int)current);
                    if (previous == current)
                    {
                        break;
                    }

                    current = previous;
                }
            }

            return true;
        }

        // background_object_marked without clearing the mark. Everything outside of the range of the background
        // GC is considered live.
        private static unsafe bool BackgroundObjectMarked(BackgroundMarkView* view, byte* objectAddress)
        {
            if (objectAddress < view->SavedLowestAddress || objectAddress >= view->SavedHighestAddress)
            {
                return true;
            }

            nuint bit = PlanMarkBitOf(objectAddress);
            return ((*view->MarkArray)[bit / 32] & (1u << (int)(bit % 32))) != 0;
        }

        private static unsafe bool IsFreeObject(BackgroundMarkView* view, byte* objectAddress) =>
            (nuint)GetMethodTable(objectAddress) == view->FreeObjectMethodTable;

        // The length of a free object uses the whole word, unlike the one of an array.
        private static unsafe nuint GetUohObjectSize(BackgroundMarkView* view, byte* objectAddress)
        {
            return IsFreeObject(view, objectAddress)
                ? view->UnusedArrayBaseSize + *(nuint*)(objectAddress + sizeof(nuint))
                : GetObjectSize(objectAddress);
        }

        // allow_fgc. Objects in the ephemeral generations can move during this call.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void AllowForegroundGC(BackgroundMarkView* view)
        {
            if (Volatile.Read(ref *view->SuspensionPending) > 0)
            {
                InternalCalls.RhpGCHeapAllowForegroundGC(view->Heap);
            }
        }
    }
}
