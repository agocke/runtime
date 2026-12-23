// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Plans the compaction of the LOH by computing where each marked object goes. Objects move to lower
    // addresses in the order they are in, except for pinned ones, which stay where they are.
    internal static partial class RuntimeExports
    {
        private const uint PlanLohQueueFull = 0;
        private const uint PlanLohSucceeded = 1;
        private const uint PlanLohHeapCorrupted = 2;

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct PlanLohView
        {
            internal byte* Heap;
            internal HeapSegmentPrefix* FirstSegment;

            // The allocation context of the generation, that is the space objects are moved to.
            internal byte** AllocationPointer;
            internal byte** AllocationLimit;
            internal HeapSegmentPrefix** AllocationSegment;
            internal byte** PinnedQueue;
            internal nuint* PinnedQueueLength;
            internal nuint* PinnedQueueTop;
            internal nuint* PinnedQueueBottom;
            internal nuint MarkSize;
            internal nuint OffsetMarkFirst;
            internal nuint OffsetMarkLength;
            internal nuint OffsetPlanAllocated;

            // The size of the free object that precedes each object.
            internal nuint PaddingSize;
        }

        [RuntimeExport("RhpGCHeapPlanLoh")]
        internal static unsafe uint RhpGCHeapPlanLoh(PlanLohView* view)
        {
            const nuint Marked = 1;
            const uint PinnedBit = 0x20000000;

            *view->PinnedQueueTop = 0;
            *view->PinnedQueueBottom = 0;

            HeapSegmentPrefix* segment = view->FirstSegment;
            for (HeapSegmentPrefix* current = segment; current is not null; current = current->Next)
            {
                PlanAllocated(view, current) = current->Mem;
            }

            byte* objectAddress = segment->Mem;
            *view->AllocationPointer = objectAddress;
            *view->AllocationLimit = objectAddress;
            *view->AllocationSegment = segment;

            while (true)
            {
                if (objectAddress >= segment->Allocated)
                {
                    segment = segment->Next;
                    if (segment is null)
                    {
                        break;
                    }

                    // The region can be empty, so check again.
                    objectAddress = segment->Mem;
                    continue;
                }

                nuint objectSize = AlignCompactedObjectSize(GetObjectSize(objectAddress));
                if ((*(nuint*)objectAddress & Marked) != 0)
                {
                    byte* newAddress;
                    if ((*((uint*)objectAddress - 1) & PinnedBit) != 0)
                    {
                        // The pinned bit is not cleared yet, so that the compact phase can check how big the
                        // free object in front of the pinned one should be. The queue entry stores that.
                        if (!EnqueuePinnedLohObject(view, objectAddress, objectSize))
                        {
                            return PlanLohQueueFull;
                        }

                        newAddress = objectAddress;
                    }
                    else
                    {
                        newAddress = AllocateInCondemnedLoh(view, objectSize);
                        if (newAddress is null)
                        {
                            return PlanLohHeapCorrupted;
                        }
                    }

                    // The distance goes into the padding in front of the object.
                    *(nint*)(objectAddress - 2 * sizeof(nuint)) = (nint)(newAddress - objectAddress);
                }

                objectAddress += (nint)objectSize;
            }

            FinishPinnedLohObjects(view);
            PlanAllocated(view, *view->AllocationSegment) = *view->AllocationPointer;
            *view->AllocationPointer = null;
            *view->AllocationLimit = null;
            return PlanLohSucceeded;
        }

        // Handles the pinned objects that nothing was allocated after.
        private static unsafe void FinishPinnedLohObjects(PlanLohView* view)
        {
            while (*view->PinnedQueueBottom != *view->PinnedQueueTop)
            {
                byte* entry = PinnedLohEntry(view, (*view->PinnedQueueBottom)++);
                byte* plug = *(byte**)(entry + (nint)view->OffsetMarkFirst);
                nuint length = *(nuint*)(entry + (nint)view->OffsetMarkLength);

                // The pinned object can be in a later region than the allocation context.
                HeapSegmentPrefix* segment = HeapSegmentReadWrite(*view->AllocationSegment);
                while (plug < *view->AllocationPointer || plug >= segment->Allocated)
                {
                    Debug.Assert(plug < segment->Mem || plug > segment->Reserved);
                    Debug.Assert(*view->AllocationPointer >= segment->Mem);
                    Debug.Assert(*view->AllocationPointer <= segment->Committed);
                    PlanAllocated(view, segment) = *view->AllocationPointer;
                    segment = HeapSegmentNextReadWrite(segment);
                    *view->AllocationSegment = segment;
                    *view->AllocationPointer = segment->Mem;
                }

                *(nuint*)(entry + (nint)view->OffsetMarkLength) = (nuint)(plug - *view->AllocationPointer);
                *view->AllocationPointer = plug + (nint)length;
            }
        }

        private static unsafe bool EnqueuePinnedLohObject(PlanLohView* view, byte* plug, nuint length)
        {
            if (*view->PinnedQueueLength <= *view->PinnedQueueTop &&
                InternalCalls.RhpGCHeapPlanGrowLohPinnedQueue(view->Heap) == 0)
            {
                return false;
            }

            byte* entry = PinnedLohEntry(view, *view->PinnedQueueTop);
            *(byte**)(entry + (nint)view->OffsetMarkFirst) = plug;
            *(nuint*)(entry + (nint)view->OffsetMarkLength) = length;
            (*view->PinnedQueueTop)++;
            LimitLohAllocationToNextPin(view);
            return true;
        }

        // Ends the allocation context at the oldest pinned object if that is in it.
        private static unsafe void LimitLohAllocationToNextPin(PlanLohView* view)
        {
            if (*view->PinnedQueueBottom == *view->PinnedQueueTop)
            {
                return;
            }

            byte* plug = OldestPinnedLohObject(view);
            if (plug >= *view->AllocationPointer && plug < *view->AllocationLimit)
            {
                *view->AllocationLimit = plug;
            }
            else
            {
                Debug.Assert(plug >= *view->AllocationPointer || plug < (*view->AllocationSegment)->Mem);
            }
        }

        // Returns null when there is no space, which can only happen if the heap is corrupted.
        private static unsafe byte* AllocateInCondemnedLoh(PlanLohView* view, nuint size)
        {
            while (true)
            {
                HeapSegmentPrefix* segment = *view->AllocationSegment;
                ref byte* planAllocated = ref PlanAllocated(view, segment);
                byte* pointer = *view->AllocationPointer;
                byte* limit = *view->AllocationLimit;
                if (LohSizeFits(view, size, pointer, limit, limit == planAllocated))
                {
                    Debug.Assert(pointer >= segment->Mem);
                    byte* result = pointer + (nint)view->PaddingSize;
                    *view->AllocationPointer = result + (nint)size;
                    Debug.Assert(*view->AllocationPointer <= limit);
                    return result;
                }

                bool hasPins = *view->PinnedQueueBottom != *view->PinnedQueueTop;
                if (hasPins && limit == OldestPinnedLohObject(view))
                {
                    // Continue after the pinned object.
                    byte* entry = PinnedLohEntry(view, (*view->PinnedQueueBottom)++);
                    nuint length = *(nuint*)(entry + (nint)view->OffsetMarkLength);
                    *(nuint*)(entry + (nint)view->OffsetMarkLength) = (nuint)(limit - pointer);
                    *view->AllocationPointer = limit + (nint)length;
                    *view->AllocationLimit = planAllocated;
                }
                else if (limit != planAllocated)
                {
                    *view->AllocationLimit = planAllocated;
                }
                else if (planAllocated != segment->Committed)
                {
                    planAllocated = segment->Committed;
                    *view->AllocationLimit = planAllocated;
                }
                else if (LohSizeFits(view, size, pointer, segment->Reserved, isEnd: true) &&
                    InternalCalls.RhpGCHeapPlanGrowSegment(
                        view->Heap, segment, pointer + (nint)(size + view->PaddingSize)) != 0)
                {
                    planAllocated = segment->Committed;
                    *view->AllocationLimit = planAllocated;
                }
                else
                {
                    // All the pinned objects of this region must have been consumed.
                    if (hasPins)
                    {
                        byte* plug = OldestPinnedLohObject(view);
                        if (plug < segment->Allocated && plug >= pointer)
                        {
                            return null;
                        }
                    }

                    Debug.Assert(pointer >= segment->Mem && pointer <= segment->Committed);
                    planAllocated = pointer;
                    HeapSegmentPrefix* nextSegment = segment->Next;
                    if (nextSegment is null)
                    {
                        return null;
                    }

                    *view->AllocationSegment = nextSegment;
                    *view->AllocationPointer = nextSegment->Mem;
                    *view->AllocationLimit = nextSegment->Mem;
                }

                LimitLohAllocationToNextPin(view);
            }
        }

        private static unsafe bool LohSizeFits(PlanLohView* view, nuint size, byte* pointer, byte* limit, bool isEnd)
        {
            // There is no need for padding behind an object at the end.
            nuint padding = isEnd ? view->PaddingSize : 2 * view->PaddingSize;
            return pointer + (nint)(padding + size) <= limit;
        }

        private static unsafe byte* PinnedLohEntry(PlanLohView* view, nuint index) =>
            *view->PinnedQueue + (nint)(index * view->MarkSize);

        private static unsafe byte* OldestPinnedLohObject(PlanLohView* view) =>
            *(byte**)(PinnedLohEntry(view, *view->PinnedQueueBottom) + (nint)view->OffsetMarkFirst);

        private static unsafe ref byte* PlanAllocated(PlanLohView* view, HeapSegmentPrefix* segment) =>
            ref *(byte**)((byte*)segment + (nint)view->OffsetPlanAllocated);
    }
}
