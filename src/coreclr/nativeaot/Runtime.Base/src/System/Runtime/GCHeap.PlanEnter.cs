// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // What the plan phase does before it plans a region: it finds the marked objects of the region in the mark
    // list, and sweeps the region right away if nearly everything in it survived.
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct PlanEnterView
        {
            internal ThreadGapView FreeObjects;
            internal byte*** MarkList;
            internal byte*** MarkListIndex;
            internal byte*** MarkListEnd;

            // Where the pieces from different heaps are merged. This and Heaps are null with a single heap.
            internal byte** MarkListCopy;
            internal byte** Heaps;
            internal byte* RegionToGeneration;
            internal HeapSegmentPrefix** ReservedFreeRegions;
            internal int* RegionsSweptIntoOldestGeneration;
            internal nuint MarkListLength;
            internal nuint FirstRegionIndex;
            internal nuint BasicRegionSize;
            internal nuint OffsetMarkListPieceStart;
            internal nuint OffsetMarkListPieceEnd;
            internal nuint OffsetRegionOldCardSurvived;
            internal nuint OffsetRegionPlanGenerationNumber;
            internal nuint OffsetRegionFreeListHead;
            internal nuint OffsetRegionFreeListTail;
            internal nuint OffsetRegionFreeListSize;
            internal nuint OffsetRegionFreeObjectSize;
            internal int HeapCount;
            internal int SegmentShift;
            internal int CanSweepInPlan;
            internal int SweptInPlanFlag;
        }

        private const int SweepInPlanSurvivalPercent = 90;
        private const int SweepInPlanOldCardSurvivalPercent = 90;

        private static unsafe void FindRegionMarkList(PlanPlugsView* view, PlanPlugsState* state)
        {
            PlanEnterView* enter = view->Enter;
            if (enter->Heaps is not null)
            {
                MergeRegionMarkList(enter, state);
                return;
            }

            state->MarkListEnd = FindFirstMarkListEntry(*enter->MarkList, *enter->MarkListIndex, state->End);
            state->MarkListNext = FindFirstMarkListEntry(*enter->MarkList, state->MarkListEnd, state->Region->Mem);
        }

        // Finds the first entry that is not below the address in a sorted part of the mark list.
        private static unsafe byte** FindFirstMarkListEntry(byte** first, byte** end, byte* address)
        {
            Debug.Assert(first <= end);
            nuint low = 0;
            nuint high = (nuint)(end - first);
            while (low < high)
            {
                nuint middle = low + (high - low) / 2;
                if (first[middle] < address)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return first + (nint)low;
        }

        // Any heap may have marked objects in the region, so each has a sorted piece of mark list for it.
        private static unsafe void MergeRegionMarkList(PlanEnterView* enter, PlanPlugsState* state)
        {
            nuint regionIndex = ((nuint)state->Region->Mem >> enter->SegmentShift) - enter->FirstRegionIndex;
            byte*** sources = stackalloc byte**[enter->HeapCount];
            byte*** sourceEnds = stackalloc byte**[enter->HeapCount];
            int sourceCount = 0;
            for (int i = 0; i < enter->HeapCount; i++)
            {
                byte* heap = enter->Heaps[i];
                byte** pieceStart = (*(byte****)(heap + (nint)enter->OffsetMarkListPieceStart))[regionIndex];
                byte** pieceEnd = (*(byte****)(heap + (nint)enter->OffsetMarkListPieceEnd))[regionIndex];
                if (pieceStart < pieceEnd)
                {
                    AssertMarkListIsSorted(pieceStart, pieceEnd);
                    sources[sourceCount] = pieceStart;
                    sourceEnds[sourceCount] = pieceEnd;
                    sourceCount++;
                }
            }

            *enter->MarkList = enter->MarkListCopy;
            *enter->MarkListIndex = enter->MarkListCopy;
            *enter->MarkListEnd = enter->MarkListCopy + (nint)enter->MarkListLength - 1;
            if (sourceCount == 1)
            {
                // There is nothing to merge, so the piece can be used where it is.
                *enter->MarkList = sources[0];
                *enter->MarkListIndex = sourceEnds[0];
                *enter->MarkListEnd = sourceEnds[0];
            }
            else if (sourceCount > 1)
            {
                while (sourceCount > 1)
                {
                    int lowestSource = 0;
                    byte* lowest = *sources[0];
                    byte* secondLowest = *sources[1];
                    for (int i = 1; i < sourceCount; i++)
                    {
                        if (lowest > *sources[i])
                        {
                            secondLowest = lowest;
                            lowest = *sources[i];
                            lowestSource = i;
                        }
                        else if (secondLowest > *sources[i])
                        {
                            secondLowest = *sources[i];
                        }
                    }

                    // Take everything up to the next entry of another source. That is often the whole source.
                    byte** end = sourceEnds[lowestSource];
                    if (end[-1] > secondLowest)
                    {
                        end = sources[lowestSource];
                        while (end < sourceEnds[lowestSource] && *end <= secondLowest)
                        {
                            end++;
                        }
                    }

                    if (!AppendToMarkList(enter, sources[lowestSource], end))
                    {
                        state->UseMarkList = 0;
                        state->MarkListNext = null;
                        return;
                    }

                    sources[lowestSource] = end;
                    if (end >= sourceEnds[lowestSource])
                    {
                        sourceCount--;
                        sources[lowestSource] = sources[sourceCount];
                        sourceEnds[lowestSource] = sourceEnds[sourceCount];
                    }
                }

                if (!AppendToMarkList(enter, sources[0], sourceEnds[0]))
                {
                    state->UseMarkList = 0;
                    state->MarkListNext = null;
                    return;
                }
            }

            AssertMarkListIsSorted(*enter->MarkList, *enter->MarkListIndex);
            state->MarkListNext = *enter->MarkList;
            state->MarkListEnd = *enter->MarkListIndex;
        }

        // Returns false if that fills the mark list, in which case it can't be used.
        private static unsafe bool AppendToMarkList(PlanEnterView* enter, byte** start, byte** end)
        {
            byte** destination = *enter->MarkListIndex;
            byte** limit = *enter->MarkListEnd + 1;
            while (start < end && destination < limit)
            {
                *destination++ = *start++;
            }

            *enter->MarkListIndex = destination;
            return destination < limit;
        }

        [Conditional("DEBUG")]
        private static unsafe void AssertMarkListIsSorted(byte** start, byte** end)
        {
            for (byte** entry = start; entry < end - 1; entry++)
            {
                Debug.Assert(entry[0] <= entry[1]);
            }
        }

        // Also sets the planned generation of the region if it should be swept.
        private static unsafe bool ShouldSweepInPlan(PlanPlugsView* view, HeapSegmentPrefix* region)
        {
            PlanEnterView* enter = view->Enter;
            if (enter->CanSweepInPlan == 0)
            {
                return false;
            }

            *((byte*)region + (nint)view->OffsetRegionSweptInPlan) = 0;
            int generation = RegionGeneration(view, region);
            int* planGeneration = (int*)((byte*)region + (nint)enter->OffsetRegionPlanGenerationNumber);
            Debug.Assert(generation == *planGeneration);
            int newGeneration = generation;
            if (view->Promotion != 0 && generation < view->MaxGeneration)
            {
                newGeneration++;
            }

            bool shouldSweep = false;
            nuint survived = *(nuint*)((byte*)region + (nint)view->OffsetRegionSurvived);
            if ((byte)((double)survived * 100.0 / (double)enter->BasicRegionSize) >= SweepInPlanSurvivalPercent)
            {
                InternalCalls.RhpGCHeapPlanSetRegionGeneration(view->Heap, region, newGeneration);
                shouldSweep = true;
            }

            // If old objects keep nearly all of the region alive, it goes to the oldest generation right away.
            int oldCardSurvived = *(int*)((byte*)region + (nint)enter->OffsetRegionOldCardSurvived);
            int* sweptIntoOldest = &enter->RegionsSweptIntoOldestGeneration[generation];
            if (view->Promotion != 0 &&
                newGeneration < view->MaxGeneration &&
                (int)((double)oldCardSurvived * 100.0 / (double)enter->BasicRegionSize) >= SweepInPlanOldCardSurvivalPercent)
            {
                view->PlannedRegionsPerGeneration[*planGeneration]--;
                InternalCalls.RhpGCHeapPlanSetRegionGeneration(view->Heap, region, view->MaxGeneration);
                (*sweptIntoOldest)++;
                shouldSweep = true;
            }

            if (shouldSweep &&
                newGeneration < view->MaxGeneration &&
                *sweptIntoOldest == view->RegionsPerGeneration[generation])
            {
                // All regions of the generation go to the oldest one, but each generation needs at
                // least one. The new region is kept aside, as the free regions may be used for other purposes.
                Debug.Assert(generation == 0);
                HeapSegmentPrefix* reservedRegion = InternalCalls.RhpGCHeapGetFreeRegion(view->Heap, generation);
                if (reservedRegion is not null)
                {
                    enter->ReservedFreeRegions[generation] = reservedRegion;
                }
                else
                {
                    (*sweptIntoOldest)--;
                    view->PlannedRegionsPerGeneration[*planGeneration]--;
                    InternalCalls.RhpGCHeapPlanSetRegionGeneration(view->Heap, region, newGeneration);
                }
            }

            return shouldSweep;
        }

        // Turns the gaps between marked objects into free objects. The region collects them, as the generation that
        // it ends up in gets them only when the regions are threaded.
        private static unsafe void SweepRegionInPlan(PlanPlugsView* view, PlanPlugsState* state)
        {
            PlanEnterView* enter = view->Enter;
            HeapSegmentPrefix* region = state->Region;
            *((byte*)region + (nint)view->OffsetRegionSweptInPlan) = 1;
            enter->RegionToGeneration[(nuint)region->Mem >> enter->SegmentShift] |= (byte)enter->SweptInPlanFlag;

            *(byte**)((byte*)region + (nint)enter->OffsetRegionFreeListHead) = null;
            *(byte**)((byte*)region + (nint)enter->OffsetRegionFreeListTail) = null;
            *(nuint*)((byte*)region + (nint)enter->OffsetRegionFreeListSize) = 0;
            *(nuint*)((byte*)region + (nint)enter->OffsetRegionFreeObjectSize) = 0;

            byte* objectAddress = region->Mem;
            byte* lastMarkedObject = null;
            byte* lastMarkedObjectEnd = region->Mem;
            nuint survived = 0;
            while (objectAddress < state->End)
            {
                byte* nextObject;
                if (IsPlanMarked(objectAddress))
                {
                    if (IsPlanPinned(objectAddress))
                    {
                        *((uint*)objectAddress - 1) &= ~PlanPinnedBit;
                    }

                    *(nuint*)objectAddress &= ~PlanMarkedBit;
                    nuint size = GetObjectSize(objectAddress);
                    nextObject = objectAddress + (nint)AlignCompactedObjectSize(size);
                    lastMarkedObject = objectAddress;
                    lastMarkedObjectEnd = nextObject;
                    survived += size;
                }
                else
                {
                    nextObject = FindNextMarked(view, state, objectAddress);
                    if (nextObject > objectAddress && nextObject != state->End)
                    {
                        nuint freeSize = (nuint)(nextObject - objectAddress);
                        MakeUnusedArray(&enter->FreeObjects, objectAddress, freeSize);
                        AddFreeObjectToRegion(enter, region, objectAddress, freeSize);
                    }
                }

                nuint brick = PlanBrickOf(view, objectAddress);
                nuint nextBrick = PlanBrickOf(view, nextObject);
                if (nextBrick != brick)
                {
                    SetBrick(view->BrickTable, brick, (nint)(objectAddress - PlanBrickAddress(view, brick)));
                    for (nuint laterBrick = brick + 1; laterBrick < nextBrick; laterBrick++)
                    {
                        SetBrick(view->BrickTable, laterBrick, (nint)brick - (nint)laterBrick);
                    }
                }

                objectAddress = nextObject;
            }

            if (lastMarkedObject is not null)
            {
                // The loop doesn't always set the brick that the last object ends in.
                nuint startBrick = PlanBrickOf(view, lastMarkedObject);
                nuint endBrick = PlanBrickOf(view, lastMarkedObjectEnd - 1);
                SetBrick(
                    view->BrickTable,
                    endBrick,
                    startBrick == endBrick
                        ? (nint)(lastMarkedObject - PlanBrickAddress(view, startBrick))
                        : (nint)startBrick - (nint)endBrick);
            }

            nuint recordedSurvived = *(nuint*)((byte*)region + (nint)view->OffsetRegionSurvived);
            Debug.Assert(view->MultipleHeaps != 0 ? survived <= recordedSurvived : survived == recordedSurvived);
            SaveRegionAllocated(view, region);
            region->Allocated = lastMarkedObjectEnd;
            *RegionPlanAllocated(view, region) = lastMarkedObjectEnd;

            int planGeneration = *(int*)((byte*)region + (nint)enter->OffsetRegionPlanGenerationNumber);
            if (planGeneration < RegionGeneration(view, region))
            {
                *PlanGenerationField(view, planGeneration, view->OffsetGenerationAllocationSize) += recordedSurvived;
            }
        }

        private static unsafe void AddFreeObjectToRegion(
            PlanEnterView* enter, HeapSegmentPrefix* region, byte* freeObject, nuint size)
        {
            if (size < enter->FreeObjects.MinFreeListSize)
            {
                *(nuint*)((byte*)region + (nint)enter->OffsetRegionFreeObjectSize) += size;
                return;
            }

            byte** head = (byte**)((byte*)region + (nint)enter->OffsetRegionFreeListHead);
            byte** tail = (byte**)((byte*)region + (nint)enter->OffsetRegionFreeListTail);
            ((byte**)freeObject)[2] = null;
            if (*head is not null)
            {
                Debug.Assert(*tail is not null);
                ((byte**)*tail)[2] = freeObject;
            }
            else
            {
                *head = freeObject;
            }

            *tail = freeObject;
            *(nuint*)((byte*)region + (nint)enter->OffsetRegionFreeListSize) += size;
        }

        private static unsafe void SaveRegionAllocated(PlanPlugsView* view, HeapSegmentPrefix* region)
        {
            byte** savedAllocated = (byte**)((byte*)region + (nint)view->OffsetRegionSavedAllocated);
            if (view->MultipleHeaps != 0 || *savedAllocated is null)
            {
                *savedAllocated = region->Allocated;
            }
        }
    }
}
