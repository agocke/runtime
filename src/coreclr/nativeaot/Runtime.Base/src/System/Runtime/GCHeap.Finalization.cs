// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

using Internal.Runtime;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // The queue of objects with finalizers, see CFinalize. The caller holds its lock, or has suspended the other threads.
    //
    // The queue is an array that is divided into segments: one for each generation with the objects that are registered,
    // starting with the oldest one, one each for the objects whose critical or other finalizer has to run, and the free
    // rest. An object moves to another segment by moving through all segments in between, one swap for each.
    internal static partial class RuntimeExports
    {
        private const int FinalizeGenerationCount = 5;
        private const int CriticalFinalizerSegment = FinalizeGenerationCount;
        private const int FinalizerSegment = FinalizeGenerationCount + 1;
        private const int FinalizeFreeSegment = FinalizeGenerationCount + 2;
        private const int FinalizerRunBit = 0x40000000;
        private const uint HasCriticalFinalizerFlag = 2;

        // Has to match the start of CFinalize.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct FinalizeQueue
        {
            // The end of each segment but the last one.
            internal byte** FillPointer0;
            internal byte** FillPointer1;
            internal byte** FillPointer2;
            internal byte** FillPointer3;
            internal byte** FillPointer4;
            internal byte** FillPointer5;
            internal byte** FillPointer6;
            internal byte** Array;
            internal byte** EndArray;
            internal nuint PromotedCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct FinalizeGenerationView
        {
            internal byte* LowestAddress;
            internal byte* HighestAddress;
            internal byte* RegionMap;
            internal uint RegionShift;
            internal uint RegionGenerationMask;
        }

        private static int FinalizeSegmentOf(int generation)
        {
            Debug.Assert((uint)generation < FinalizeGenerationCount);
            return FinalizeGenerationCount - generation - 1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe byte*** FinalizeSegmentStart(FinalizeQueue* queue, int segment)
        {
            return segment != 0 ? &queue->FillPointer0 + (segment - 1) : &queue->Array;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe byte*** FinalizeSegmentLimit(FinalizeQueue* queue, int segment)
        {
            return segment == FinalizeFreeSegment ? &queue->EndArray : &queue->FillPointer0 + segment;
        }

        private static unsafe bool IsFinalizeSegmentEmpty(FinalizeQueue* queue, int segment)
        {
            return *FinalizeSegmentStart(queue, segment) == *FinalizeSegmentLimit(queue, segment);
        }

        // Also works if the memory overlaps.
        private static unsafe void MoveFinalizeItems(byte** destination, byte** source, nuint count)
        {
            if (destination <= source)
            {
                for (nuint i = 0; i < count; i++)
                {
                    destination[i] = source[i];
                }
            }
            else
            {
                for (nuint i = count; i > 0; i--)
                {
                    destination[i - 1] = source[i - 1];
                }
            }
        }

        // Adds an object to the segment of its generation. There has to be space for it.
        [RuntimeExport("RhpGCHeapAddFinalizeItem")]
        internal static unsafe void RhpGCHeapAddFinalizeItem(FinalizeQueue* queue, int generation, byte* item)
        {
            byte*** limit = FinalizeSegmentStart(queue, FinalizeFreeSegment);
            Debug.Assert(*limit != queue->EndArray);
            byte*** destinationLimit = FinalizeSegmentLimit(queue, FinalizeSegmentOf(generation));
            do
            {
                // Make space at the start of the segment by moving its first element to its end.
                if (*limit != *(limit - 1))
                {
                    **limit = **(limit - 1);
                }

                (*limit)++;
                limit--;
            }
            while (limit > destinationLimit);

            **limit = item;
            (*limit)++;
        }

        // Removes and returns an object whose finalizer has to run, or returns null.
        [RuntimeExport("RhpGCHeapTakeFinalizeItem")]
        internal static unsafe byte* RhpGCHeapTakeFinalizeItem(FinalizeQueue* queue, int onlyNonCritical)
        {
            if (!IsFinalizeSegmentEmpty(queue, FinalizerSegment))
            {
                return *--*FinalizeSegmentLimit(queue, FinalizerSegment);
            }

            if (onlyNonCritical == 0 && !IsFinalizeSegmentEmpty(queue, CriticalFinalizerSegment))
            {
                // The segment after this one is empty, so both limits can be adjusted without moving anything.
                byte* item = *--*FinalizeSegmentLimit(queue, CriticalFinalizerSegment);
                --*FinalizeSegmentLimit(queue, FinalizerSegment);
                return item;
            }

            return null;
        }

        private static unsafe void MoveFinalizeItem(FinalizeQueue* queue, byte** from, int fromSegment, int toSegment)
        {
            Debug.Assert(fromSegment != toSegment);

            // Each iteration places the item at the boundary that is closest to the destination, and then moves the
            // boundary past it.
            int step = fromSegment > toSegment ? -1 : 1;
            byte** source = from;
            for (int i = fromSegment; i != toSegment; i += step)
            {
                byte*** fill = &queue->FillPointer0 + (step < 0 ? i - 1 : i);
                byte** destination = step < 0 ? *fill : *fill - 1;
                if (source != destination)
                {
                    byte* item = *source;
                    *source = *destination;
                    *destination = item;
                }

                *fill -= step;
                source = destination;
            }
        }

        // Finds the registered objects of the condemned generations that aren't promoted, and moves them to the segments of
        // objects whose finalizer has to run. Returns whether there are any objects in these segments.
        [RuntimeExport("RhpGCHeapScanForFinalization")]
        internal static unsafe uint RhpGCHeapScanForFinalization(FinalizeQueue* queue, int generation)
        {
            queue->PromotedCount = 0;
            for (int segment = FinalizeSegmentOf(generation); segment <= FinalizeSegmentOf(0); segment++)
            {
                byte** end = *FinalizeSegmentStart(queue, segment);
                for (byte** current = *FinalizeSegmentLimit(queue, segment) - 1; current >= end; current--)
                {
                    byte* item = *current;
                    if (InternalCalls.RhpGCHeapIsPromoted(item) != 0)
                    {
                        continue;
                    }

                    int destination;
                    ref int header = ref *(int*)(item - sizeof(int));
                    if (InternalCalls.RhpGCHeapEagerFinalized(item) != 0)
                    {
                        destination = FinalizeFreeSegment;
                    }
                    else if ((header & FinalizerRunBit) != 0)
                    {
                        // The finalizer isn't wanted. Reset the bit so that the object is put back on the queue if it is
                        // resurrected and registered again.
                        destination = FinalizeFreeSegment;
                        int bits;
                        do
                        {
                            bits = header;
                        }
                        while (Interlocked.CompareExchange(ref header, bits & ~FinalizerRunBit, bits) != bits);
                    }
                    else
                    {
                        queue->PromotedCount++;
                        MethodTable* methodTable = *(MethodTable**)item;
                        destination = (methodTable->ExtendedFlags & HasCriticalFinalizerFlag) != 0 ?
                            CriticalFinalizerSegment :
                            FinalizerSegment;
                    }

                    MoveFinalizeItem(queue, current, segment, destination);
                }
            }

            return !IsFinalizeSegmentEmpty(queue, FinalizerSegment) ||
                !IsFinalizeSegmentEmpty(queue, CriticalFinalizerSegment) ? 1u : 0u;
        }

        // Moves the registered objects to the segments of the generations that they are in after a GC.
        [RuntimeExport("RhpGCHeapUpdateFinalizeGenerations")]
        internal static unsafe void RhpGCHeapUpdateFinalizeGenerations(
            FinalizeQueue* queue, FinalizeGenerationView* view, int generation, int maxGeneration, uint youngestGenerationEmpty)
        {
            if (youngestGenerationEmpty != 0)
            {
                // All objects were promoted by one generation.
                for (int i = generation + 1 < maxGeneration ? generation + 1 : maxGeneration; i > 0; i--)
                {
                    *FinalizeSegmentLimit(queue, FinalizeSegmentOf(i)) = *FinalizeSegmentLimit(queue, FinalizeSegmentOf(i - 1));
                }

                return;
            }

            for (int i = generation; i >= 0; i--)
            {
                int segment = FinalizeSegmentOf(i);
                byte*** limit = FinalizeSegmentLimit(queue, segment);
                for (byte** current = *FinalizeSegmentStart(queue, segment); current < *limit; current++)
                {
                    byte* item = *current;

                    // Objects outside of the range are never moved to another generation.
                    Debug.Assert(item >= view->LowestAddress && item < view->HighestAddress);
                    int newGeneration = view->RegionMap[(nuint)item >> (int)view->RegionShift] & (int)view->RegionGenerationMask;
                    if (newGeneration != i)
                    {
                        Debug.Assert(newGeneration <= maxGeneration);
                        MoveFinalizeItem(queue, current, segment, FinalizeSegmentOf(newGeneration));
                        if (newGeneration < i)
                        {
                            // Another object took the place of the demoted one.
                            current--;
                        }
                    }
                }
            }
        }

        // Moves the objects to a new, larger array.
        [RuntimeExport("RhpGCHeapGrowFinalizeQueue")]
        internal static unsafe void RhpGCHeapGrowFinalizeQueue(FinalizeQueue* queue, byte** newArray, nuint newSize)
        {
            MoveFinalizeItems(newArray, queue->Array, (nuint)(queue->EndArray - queue->Array));
            for (int i = 0; i < FinalizeFreeSegment; i++)
            {
                byte*** limit = FinalizeSegmentLimit(queue, i);
                *limit = newArray + (*limit - queue->Array);
            }

            queue->Array = newArray;
            queue->EndArray = newArray + newSize;
        }

        // Moves the objects of another queue to this one. The array can be the current one if it is large enough.
        [RuntimeExport("RhpGCHeapMergeFinalizeQueues")]
        internal static unsafe void RhpGCHeapMergeFinalizeQueues(
            FinalizeQueue* queue, FinalizeQueue* other, byte** newArray, nuint newSize)
        {
            // Go backward, so that nothing is overwritten that still has to be copied.
            for (int i = FinalizeFreeSegment - 1; i >= 0; i--)
            {
                nuint index = (nuint)(*FinalizeSegmentStart(queue, i) - queue->Array);
                nuint otherIndex = (nuint)(*FinalizeSegmentStart(other, i) - other->Array);
                nuint limit = (nuint)(*FinalizeSegmentLimit(queue, i) - queue->Array);
                nuint otherLimit = (nuint)(*FinalizeSegmentLimit(other, i) - other->Array);
                MoveFinalizeItems(newArray + index + otherIndex, queue->Array + index, limit - index);
                MoveFinalizeItems(newArray + limit + otherIndex, other->Array + otherIndex, otherLimit - otherIndex);
            }

            for (int i = FinalizeFreeSegment - 1; i >= 0; i--)
            {
                byte*** limit = FinalizeSegmentLimit(queue, i);
                byte*** otherLimit = FinalizeSegmentLimit(other, i);
                *limit = newArray + (*limit - queue->Array) + (*otherLimit - other->Array);
                *otherLimit = other->Array;
            }

            if (queue->Array != newArray)
            {
                queue->Array = newArray;
                queue->EndArray = newArray + newSize;
            }
        }

        // Moves half of the objects of each segment to another queue, which is empty and has enough space.
        [RuntimeExport("RhpGCHeapSplitFinalizeQueue")]
        internal static unsafe void RhpGCHeapSplitFinalizeQueue(FinalizeQueue* queue, FinalizeQueue* other)
        {
            byte** start = queue->Array;
            byte** destination = queue->Array;
            byte** otherDestination = other->Array;
            for (int i = 0; i < FinalizeFreeSegment; i++)
            {
                byte*** limit = FinalizeSegmentLimit(queue, i);
                byte** end = *limit;
                nuint size = (nuint)(end - start);
                nuint otherSize = size / 2;
                nuint newSize = size - otherSize;

                MoveFinalizeItems(otherDestination, start + newSize, otherSize);
                otherDestination += otherSize;
                *FinalizeSegmentLimit(other, i) = otherDestination;

                MoveFinalizeItems(destination, start, newSize);
                destination += newSize;
                *limit = destination;
                start = end;
            }
        }
    }
}
