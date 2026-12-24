// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Internal.Runtime;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // The main loop of the plan phase. It groups the marked objects of the condemned generations into plugs,
    // decides where each plug goes, and links the plugs of each brick into a tree.
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct PlanPlugsView
        {
            internal byte* Heap;
            internal byte* GenerationTable;
            internal byte* DynamicDataTable;
            internal byte* ConsingGeneration;

            // Null when the oldest generation is condemned.
            internal byte* OlderGeneration;
            internal PlanOlderView* Older;
            internal PlanEnterView* Enter;
            internal PlanStartView* Start;
            internal PlanUndoView* Undo;
            internal byte** MarkStackArray;
            internal nuint* MarkStackLength;
            internal nuint* MarkStackTop;
            internal nuint* MarkStackBottom;
            internal short* BrickTable;
            internal byte* LowestAddress;

            // Null unless a background GC is marking. In that case the bits of dead objects must be cleared.
            internal uint* MarkArray;
            internal byte* BackgroundSavedLowestAddress;
            internal byte* BackgroundSavedHighestAddress;
            internal nuint* SavedPinnedPlugIndex;
            internal int* RegionsFreedInSweep;

            // Null in builds that don't verify the pinned queue.
            internal int* VerifyPinnedQueue;

            internal nuint GenerationSize;
            internal nuint DynamicDataSize;
            internal nuint MarkSize;
            internal nuint OffsetMarkFirst;
            internal nuint OffsetMarkLength;
            internal nuint OffsetSavedPrePlug;
            internal nuint OffsetSavedPrePlugRelocation;
            internal nuint OffsetSavedPostPlug;
            internal nuint OffsetSavedPostPlugRelocation;
            internal nuint OffsetSavedPostPlugInfoStart;
            internal nuint OffsetSavedPrePlugInfo;
            internal nuint OffsetSavedPostPlugInfo;

            // Zero in builds that don't verify the pinned queue.
            internal nuint OffsetSavedPostPlugDebug;
            internal nuint OffsetRegionSavedAllocated;
            internal nuint OffsetRegionSurvived;
            internal nuint OffsetRegionPinnedSurvived;
            internal nuint OffsetRegionSweptInPlan;
            internal nuint OffsetGenerationStartSegment;
            internal nuint OffsetGenerationAllocationPointer;
            internal nuint OffsetGenerationAllocationLimit;
            internal nuint OffsetGenerationLastFreeListAllocated;
            internal nuint OffsetSurvivedSize;
            internal nuint OffsetPinnedSurvivedSize;
            internal nuint OffsetArtificialPinnedSurvivedSize;
            internal nuint OffsetAddedPinnedSize;
            internal nuint OffsetPaddingSize;
            internal nuint AlignedMinObjectSize;
            internal nuint MinimumPrePinObjectSize;
            internal nuint PageSize;
            internal nuint* Gen0PinnedFreeSpace;
            internal byte* Gen0LargeChunkFound;
            internal nuint Gen0LargeChunkSize;
            internal nuint MaximumPaddedPlugSize;
            internal nuint OffsetMarkContextStartRegion;
            internal nuint OffsetRegionPlanAllocated;
            internal nuint OffsetRegionGenerationNumber;
            internal nuint OffsetGenerationAllocationSegment;
            internal nuint OffsetGenerationContextStartRegion;
            internal nuint OffsetGenerationCondemnedAllocated;
            internal nuint OffsetGenerationAllocationSize;
            internal nuint OffsetGenerationFreeObjectSpace;
            internal nuint OffsetGenerationPinnedSweepSize;
            internal nuint OffsetGenerationPinnedCompactSize;
            internal int* RegionsPerGeneration;
            internal int* PlannedRegionsPerGeneration;
            internal int* NewGen0RegionsInPlugPlanning;
            internal int* NewRegionsInRemainingRegions;
            internal byte* SpecialSweep;
            internal nuint* OldestPinnedCompactBeforeAdvance;
            internal nuint RegionStartOffset;

            // Output: the size of the plugs recorded for the GCFitBucketInfo event.
            internal nuint RecordedFreeListInfoSize;
            internal int CondemnedGeneration;
            internal int MaxGeneration;
            internal int Promotion;
            internal int UseMarkList;
            internal int MultipleHeaps;
            internal int RecordFreeListInfo;
            internal int FirePinnedPlugEvents;
            internal int OlderDiscardsIfNoFit;
            internal int DecidePromoteGen1Pins;
        }

        private unsafe struct PlanPlugsState
        {
            internal HeapSegmentPrefix* Region;
            internal byte* Current;
            internal byte* End;
            internal byte* PlugEnd;

            // The plug tree of the current brick.
            internal byte* Tree;
            internal byte* LastNode;
            internal nuint SequenceNumber;
            internal nuint CurrentBrick;
            internal byte** MarkListNext;
            internal byte** MarkListEnd;
            internal int UseMarkList;
            internal int PinnedSurvivedInRegion;
            internal int OldGeneration;
            internal int NewGeneration;
            internal bool AllocateInCondemned;

            // These describe the plugs since the last gap.
            internal bool LastPlugIsNotPinned;
            internal bool LastPlugIsPinned;
            internal byte* LastPinnedPlug;
            internal byte* LastObjectInPlug;

            // These describe the current plug.
            internal bool IsPinned;
            internal bool MergeWithLastPin;
        }

        [RuntimeExport("RhpGCHeapPlanPlugs")]
        internal static unsafe void RhpGCHeapPlanPlugs(PlanPlugsView* view)
        {
            StartPlan(view);

            PlanPlugsState localState = default;
            PlanPlugsState* state = &localState;
            state->UseMarkList = view->UseMarkList;
            state->OldGeneration = view->CondemnedGeneration;
            state->AllocateInCondemned = view->CondemnedGeneration == view->MaxGeneration || view->Promotion == 0;
            state->NewGeneration = state->AllocateInCondemned ? view->CondemnedGeneration : view->CondemnedGeneration + 1;
            EnterPlanRegion(view, state, FirstPlanRegion(view, state->OldGeneration));

            while (true)
            {
                if (state->Current >= state->End)
                {
                    if (!MoveToNextPlanRegion(view, state))
                    {
                        if (view->CondemnedGeneration == view->MaxGeneration - 1)
                        {
                            RecordOldestGenerationGrowth(view);
                        }

                        return;
                    }

                    continue;
                }

                state->LastPlugIsNotPinned = false;
                state->LastPlugIsPinned = false;
                state->LastPinnedPlug = null;
                state->LastObjectInPlug = null;
                while (state->Current < state->End && IsPlanMarked(state->Current))
                {
                    PlanPlug(view, state);
                }

                state->Current = FindNextMarked(view, state, state->Current);
            }
        }

        private static unsafe HeapSegmentPrefix* FirstPlanRegion(PlanPlugsView* view, int generation) =>
            HeapSegmentReadWrite(*(HeapSegmentPrefix**)(
                GenerationAddress(view->GenerationTable, view->GenerationSize, generation) +
                (nint)view->OffsetGenerationStartSegment));

        private static unsafe void EnterPlanRegion(PlanPlugsView* view, PlanPlugsState* state, HeapSegmentPrefix* region)
        {
            state->Region = region;
            state->End = region->Allocated;
            state->Current = region->Mem;
            state->PlugEnd = region->Mem;
            state->CurrentBrick = PlanBrickOf(view, region->Mem);

            if (state->UseMarkList != 0)
            {
                FindRegionMarkList(view, state);
            }

            if (ShouldSweepInPlan(view, region))
            {
                // That leaves nothing to plan in the region.
                SweepRegionInPlan(view, state);
                state->Current = state->End;
            }
        }

        // Returns false when all the condemned generations are planned.
        private static unsafe bool MoveToNextPlanRegion(PlanPlugsView* view, PlanPlugsState* state)
        {
            Debug.Assert(state->UseMarkList != 0 || state->Current == state->End);

            HeapSegmentPrefix* region = state->Region;
            if (IsSweptInPlan(view, region))
            {
                *DynamicDataField(view, state->OldGeneration, view->OffsetSurvivedSize) +=
                    *(nuint*)((byte*)region + (nint)view->OffsetRegionSurvived);
            }
            else
            {
                Debug.Assert(region->Allocated == state->End);
                SaveRegionAllocated(view, region);
                region->Allocated = state->PlugEnd;
                UpdateBrickTable(view, state, state->Current, state->PlugEnd);
                state->SequenceNumber = 0;
                state->Tree = null;
            }

            *(int*)((byte*)region + (nint)view->OffsetRegionPinnedSurvived) = state->PinnedSurvivedInRegion;
            state->PinnedSurvivedInRegion = 0;
            if (region->Mem == region->Allocated)
            {
                (*view->RegionsFreedInSweep)++;
            }

            HeapSegmentPrefix* nextRegion = HeapSegmentNextReadWrite(region);
            if (nextRegion is not null)
            {
                EnterPlanRegion(view, state, nextRegion);
                return true;
            }

            int previousNewGeneration = state->NewGeneration;
            if (state->OldGeneration <= (view->Promotion != 0 ? view->MaxGeneration - 1 : view->MaxGeneration))
            {
                state->NewGeneration--;
                state->AllocateInCondemned = true;
            }

            bool isLastGeneration = state->OldGeneration == 0;
            FinishPlanGeneration(view, previousNewGeneration, state->NewGeneration, isLastGeneration);
            if (isLastGeneration)
            {
                return false;
            }

            state->OldGeneration--;
            EnterPlanRegion(view, state, FirstPlanRegion(view, state->OldGeneration));
            return true;
        }

        private static unsafe void PlanPlug(PlanPlugsView* view, PlanPlugsState* state)
        {
            byte* plugStart = state->Current;
            byte* previousPlugEnd = state->PlugEnd;
            bool previousPlugIsNotPinned = state->LastPlugIsNotPinned;
            state->IsPinned = false;
            state->MergeWithLastPin = false;
            StorePlugGapInfo(view, state, plugStart);

            bool isBeforePin = ClearMarksInPlug(state, out nuint addedPinningSize);
            byte* plugEnd = state->Current;
            state->PlugEnd = plugEnd;
            nuint plugSize = (nuint)(plugEnd - plugStart);
            nuint artificialPinnedSize = 0;

            // It isn't worth moving a big plug by only a small distance.
            if (!state->IsPinned &&
                state->AllocateInCondemned &&
                view->CondemnedGeneration == view->MaxGeneration &&
                plugSize > 8 * view->PageSize)
            {
                nint relocation = (nint)(plugStart - *ConsingField(view, view->OffsetGenerationAllocationPointer));
                if (relocation > 0 && (nuint)relocation < plugSize / 16)
                {
                    // Unpinned plugs always end at a gap or a pinned plug.
                    Debug.Assert(!previousPlugIsNotPinned);
                    if (state->LastPinnedPlug is not null)
                    {
                        state->MergeWithLastPin = true;
                    }
                    else
                    {
                        EnqueuePinnedPlug(view, plugStart, savePrePlugInfo: false, null);
                        state->LastPinnedPlug = plugStart;
                    }

                    ConvertToPinnedPlug(state);
                    artificialPinnedSize = plugSize;
                }
            }

            *DynamicDataField(view, state->OldGeneration, view->OffsetSurvivedSize) += plugSize;

            byte* newAddress = null;
            if (!state->IsPinned)
            {
                newAddress = AllocatePlug(view, state, plugStart, plugSize, isBeforePin ? plugEnd : null, out bool convertToPinned);
                if (convertToPinned)
                {
                    Debug.Assert(state->LastPlugIsNotPinned);
                    Debug.Assert(!state->LastPlugIsPinned);
                    ConvertToPinnedPlug(state);
                    artificialPinnedSize = plugSize;
                    EnqueuePinnedPlug(view, plugStart, savePrePlugInfo: false, null);
                    state->LastPinnedPlug = plugStart;
                }
                else if (newAddress is not null && IsPlanMarked(plugStart))
                {
                    // The allocators set the mark bit of a plug that has padding in front of it.
                    *DynamicDataField(view, state->OldGeneration, view->OffsetPaddingSize) += view->AlignedMinObjectSize;
                }
            }

            if (state->IsPinned)
            {
                if (view->FirePinnedPlugEvents != 0)
                {
                    InternalCalls.RhpGCHeapPlanFirePinnedPlug(
                        plugStart, plugEnd, state->MergeWithLastPin ? 0 : NodeGapSize(plugStart));
                }

                if (state->MergeWithLastPin)
                {
                    MergeWithLastPinnedPlug(view, state->LastPinnedPlug, plugSize);
                }
                else
                {
                    Debug.Assert(state->LastPinnedPlug == plugStart);
                    SetPinnedInfo(view, plugStart, plugSize);
                }

                newAddress = plugStart;
                state->PinnedSurvivedInRegion += (int)plugSize;
                *DynamicDataField(view, state->OldGeneration, view->OffsetPinnedSurvivedSize) += plugSize;
                *DynamicDataField(view, state->OldGeneration, view->OffsetAddedPinnedSize) += addedPinningSize;
                *DynamicDataField(view, state->OldGeneration, view->OffsetArtificialPinnedSurvivedSize) += artificialPinnedSize;
            }

            // A plug never moves up within its region.
            Debug.Assert(!(newAddress > plugStart && newAddress < state->Region->Reserved));

            if (!state->MergeWithLastPin)
            {
                AddPlugToTree(view, state, plugStart, previousPlugEnd, newAddress);
            }
        }

        // Saves the parts of objects that the header of this plug, or of the next one, overwrites.
        private static unsafe void StorePlugGapInfo(PlanPlugsView* view, PlanPlugsState* state, byte* plugStart)
        {
            if (!state->LastPlugIsNotPinned && !state->LastPlugIsPinned)
            {
                Debug.Assert(plugStart == state->PlugEnd ||
                    (nuint)(plugStart - state->PlugEnd) >= view->AlignedMinObjectSize);
                SetGapSize(plugStart, (nuint)(plugStart - state->PlugEnd));
            }

            if (IsPlanPinned(plugStart))
            {
                bool savePrePlugInfo = state->LastPlugIsNotPinned || state->LastPlugIsPinned;
                state->IsPinned = true;
                state->LastPlugIsNotPinned = false;
                if (state->LastPlugIsPinned)
                {
                    state->MergeWithLastPin = true;
                    return;
                }

                state->LastPlugIsPinned = true;
                state->LastPinnedPlug = plugStart;
                EnqueuePinnedPlug(view, plugStart, savePrePlugInfo, state->LastObjectInPlug);
                if (savePrePlugInfo)
                {
                    byte* oldestGeneration = GenerationAddress(
                        view->GenerationTable, view->GenerationSize, view->MaxGeneration);
                    if (state->LastObjectInPlug ==
                        *(byte**)(oldestGeneration + (nint)view->OffsetGenerationLastFreeListAllocated))
                    {
                        *view->SavedPinnedPlugIndex = *view->MarkStackTop;
                    }

                    SetGapSize(plugStart, PlanGapRelocationPairSize);
                }
            }
            else
            {
                if (state->LastPlugIsPinned)
                {
                    SavePostPlugInfo(view, state->LastPinnedPlug, state->LastObjectInPlug, plugStart);
                    SetGapSize(plugStart, PlanGapRelocationPairSize);
                }

                state->LastPlugIsNotPinned = true;
                state->LastPlugIsPinned = false;
            }
        }

        // Moves to the end of the plug and returns whether the plug is an unpinned one that a pinned one follows.
        private static unsafe bool ClearMarksInPlug(PlanPlugsState* state, out nuint addedPinningSize)
        {
            addedPinningSize = 0;
            byte* objectAddress = state->Current;
            while (objectAddress < state->End &&
                IsPlanMarked(objectAddress) &&
                IsPlanPinned(objectAddress) == state->IsPinned)
            {
                if (state->IsPinned)
                {
                    *((uint*)objectAddress - 1) &= ~PlanPinnedBit;
                }

                *(nuint*)objectAddress &= ~PlanMarkedBit;
                Debug.Assert(GetObjectSize(objectAddress) > 0);
                state->LastObjectInPlug = objectAddress;
                objectAddress += (nint)AlignCompactedObjectSize(GetObjectSize(objectAddress));
            }

            bool isBeforePin = false;
            if (objectAddress < state->End && IsPlanMarked(objectAddress))
            {
                if (state->IsPinned)
                {
                    // Extend the pinned plug by one object, so that the next plug doesn't overwrite the end of
                    // the pinned object. That can be in use by native code.
                    *(nuint*)objectAddress &= ~PlanMarkedBit;
                    state->LastObjectInPlug = objectAddress;
                    addedPinningSize = AlignCompactedObjectSize(GetObjectSize(objectAddress));
                    objectAddress += (nint)addedPinningSize;
                }
                else
                {
                    isBeforePin = true;
                }
            }

            Debug.Assert(objectAddress <= state->End);
            state->Current = objectAddress;
            return isBeforePin;
        }

        private static unsafe byte* AllocatePlug(
            PlanPlugsView* view,
            PlanPlugsState* state,
            byte* plugStart,
            nuint plugSize,
            byte* nextPinnedPlug,
            out bool convertToPinned)
        {
            convertToPinned = false;
            if (!state->AllocateInCondemned)
            {
                byte* olderAddress = AllocateInOlderGeneration(view, plugSize, state->OldGeneration, plugStart);
                if (olderAddress is not null)
                {
                    return olderAddress;
                }

                if (view->OlderDiscardsIfNoFit != 0)
                {
                    state->AllocateInCondemned = true;
                }
            }

            byte* newAddress = AllocateInCondemnedGenerations(
                view, state, plugStart, plugSize, nextPinnedPlug, out convertToPinned);
            if (view->RecordFreeListInfo != 0)
            {
                InternalCalls.RhpGCHeapPlanRecordCondemnedPlug(view->Heap, view->OlderGeneration, plugSize);
                view->RecordedFreeListInfoSize += plugSize;
            }

            return newAddress;
        }

        private static unsafe void ConvertToPinnedPlug(PlanPlugsState* state)
        {
            state->LastPlugIsNotPinned = false;
            state->LastPlugIsPinned = true;
            state->IsPinned = true;
        }

        private static unsafe void EnqueuePinnedPlug(
            PlanPlugsView* view, byte* plug, bool savePrePlugInfo, byte* lastObjectInLastPlug)
        {
            if (*view->MarkStackLength <= *view->MarkStackTop)
            {
                // This does not return when it fails.
                InternalCalls.RhpGCHeapPlanGrowMarkStack(view->Heap);
            }

            byte* entry = PinnedPlugEntry(view, *view->MarkStackTop);
            *(byte**)(entry + (nint)view->OffsetMarkFirst) = plug;
            int flags = savePrePlugInfo ? 1 : 0;
            if (savePrePlugInfo)
            {
                byte* infoStart = plug - (nint)PlanPlugAndGapSize;
                SavePlugInfo(
                    infoStart,
                    lastObjectInLastPlug,
                    entry + (nint)view->OffsetSavedPrePlug,
                    entry + (nint)view->OffsetSavedPrePlugRelocation);
                flags |= GetShortObjectFlags(view, lastObjectInLastPlug, plug, infoStart);
            }

            *(int*)(entry + (nint)view->OffsetSavedPrePlugInfo) = flags;
            *(int*)(entry + (nint)view->OffsetSavedPostPlugInfo) = 0;
        }

        private static unsafe void SavePostPlugInfo(
            PlanPlugsView* view, byte* lastPinnedPlug, byte* lastObjectInLastPlug, byte* postPlug)
        {
            byte* entry = PinnedPlugEntry(view, *view->MarkStackTop - 1);
            Debug.Assert(lastPinnedPlug == *(byte**)(entry + (nint)view->OffsetMarkFirst));

            byte* infoStart = postPlug - (nint)PlanPlugAndGapSize;
            *(byte**)(entry + (nint)view->OffsetSavedPostPlugInfoStart) = infoStart;
            SavePlugInfo(
                infoStart,
                lastObjectInLastPlug,
                entry + (nint)view->OffsetSavedPostPlug,
                entry + (nint)view->OffsetSavedPostPlugRelocation);
            if (view->OffsetSavedPostPlugDebug != 0)
            {
                *(nuint*)(entry + (nint)view->OffsetSavedPostPlugDebug) = 1;
            }

            int shortFlags = GetShortObjectFlags(view, lastObjectInLastPlug, postPlug, infoStart);
            *(int*)(entry + (nint)view->OffsetSavedPostPlugInfo) = 1 | shortFlags;
            if (shortFlags != 0 && view->VerifyPinnedQueue is not null)
            {
                *view->VerifyPinnedQueue = 1;
            }
        }

        // Sweeping needs the original contents, without the special bits of the last object, while compacting
        // needs those bits.
        private static unsafe void SavePlugInfo(byte* infoStart, byte* lastObject, byte* saved, byte* savedRelocation)
        {
            nuint specialBits = *(nuint*)lastObject & PlanSpecialHeaderBits;
            *(nuint*)lastObject &= ~PlanSpecialHeaderBits;
            CopyGapRelocationPair(saved, infoStart);
            *(nuint*)lastObject |= specialBits;
            CopyGapRelocationPair(savedRelocation, infoStart);
        }

        // If a plug header overwrites references of the object before it, the flags say which of the saved
        // words are references.
        private static unsafe int GetShortObjectFlags(
            PlanPlugsView* view, byte* lastObject, byte* plug, byte* infoStart)
        {
            nuint lastObjectSize = (nuint)(plug - lastObject);
            if (lastObjectSize >= view->MinimumPrePinObjectSize)
            {
                return 0;
            }

            int flags = int.MinValue;
            if (ContainsGCPointers(lastObject))
            {
                int shortStartBit = sizeof(int) * 8 - 1 - (int)(PlanGapRelocationPairSize / (nuint)sizeof(byte*));
                GCDescSlotEnumerator slots = default;
                slots.Initialize(
                    GetMethodTable(lastObject),
                    lastObject,
                    lastObjectSize,
                    null,
                    useStartAddress: false,
                    (byte*)((nuint)lastObject + lastObjectSize - (nuint)sizeof(nuint)));
                while (slots.MoveNext())
                {
                    nuint gapOffset = ((nuint)slots.Current - (nuint)infoStart) / (nuint)sizeof(byte*);
                    flags |= 1 << (shortStartBit + (int)gapOffset);
                }
            }

            return flags;
        }

        private static unsafe void MergeWithLastPinnedPlug(PlanPlugsView* view, byte* lastPinnedPlug, nuint plugSize)
        {
            if (lastPinnedPlug is null)
            {
                return;
            }

            byte* entry = PinnedPlugEntry(view, *view->MarkStackTop - 1);
            Debug.Assert(lastPinnedPlug == *(byte**)(entry + (nint)view->OffsetMarkFirst));
            nuint* length = (nuint*)(entry + (nint)view->OffsetMarkLength);
            int* savedPostPlugInfo = (int*)(entry + (nint)view->OffsetSavedPostPlugInfo);
            if (*savedPostPlugInfo != 0)
            {
                // The plug that overwrote this is now part of the pinned one.
                *savedPostPlugInfo = 0;
                CopyGapRelocationPair(
                    lastPinnedPlug + (nint)(*length - PlanPlugAndGapSize),
                    entry + (nint)view->OffsetSavedPostPlug);
            }

            *length += plugSize;
        }

        private static unsafe void SetPinnedInfo(PlanPlugsView* view, byte* pinnedPlug, nuint plugSize)
        {
            byte* entry = PinnedPlugEntry(view, *view->MarkStackTop);
            Debug.Assert(pinnedPlug == *(byte**)(entry + (nint)view->OffsetMarkFirst));
            *(nuint*)(entry + (nint)view->OffsetMarkLength) = plugSize;
            (*view->MarkStackTop)++;
            LimitAllocationToNextPin(view);
        }

        private static unsafe void AddPlugToTree(
            PlanPlugsView* view, PlanPlugsState* state, byte* plugStart, byte* previousPlugEnd, byte* newAddress)
        {
            if (state->CurrentBrick != PlanBrickOf(view, plugStart))
            {
                UpdateBrickTable(view, state, plugStart, previousPlugEnd);
                state->SequenceNumber = 0;
                state->Tree = null;
            }

            nint* relocation = (nint*)(plugStart - 3 * sizeof(nuint));
            nint distance = (nint)newAddress - (nint)plugStart;
            Debug.Assert((distance & 3) == 0);
            *relocation = (*relocation & 1) | distance;
            byte* lastNode = state->LastNode;
            if (lastNode is not null &&
                NodeRelocationDistance(lastNode) == NodeRelocationDistance(plugStart) + (nint)NodeGapSize(plugStart))
            {
                // This plug goes right behind the last one.
                *relocation |= 2;
            }

            if (state->SequenceNumber == 0)
            {
                state->Tree = plugStart;
            }

            state->Tree = InsertNode(plugStart, ++state->SequenceNumber, state->Tree, lastNode);
            state->LastNode = plugStart;

            if (view->OffsetSavedPostPlugDebug != 0 && !state->IsPinned && *view->MarkStackTop > 0)
            {
                // Keep a copy of the plug header, to verify that nothing changes it.
                byte* entry = PinnedPlugEntry(view, *view->MarkStackTop - 1);
                byte* infoStart = plugStart - (nint)PlanPlugAndGapSize;
                if (*(int*)(entry + (nint)view->OffsetSavedPostPlugInfo) != 0 &&
                    *(byte**)(entry + (nint)view->OffsetSavedPostPlugInfoStart) == infoStart)
                {
                    CopyGapRelocationPair(entry + (nint)view->OffsetSavedPostPlugDebug, infoStart);
                }
            }
        }

        // Adds a node that is higher than all the others while keeping the tree balanced. The position in the
        // tree only depends on the sequence number, which starts at 1.
        private static unsafe byte* InsertNode(byte* newNode, nuint sequenceNumber, byte* tree, byte* lastNode)
        {
            if ((sequenceNumber & (sequenceNumber - 1)) == 0)
            {
                *LeftChild(newNode) = (short)(tree - newNode);
                return newNode;
            }

            if ((sequenceNumber & 1) != 0)
            {
                *RightChild(lastNode) = (short)(newNode - lastNode);
                return tree;
            }

            int setBits = 0;
            for (nuint remaining = sequenceNumber; remaining != 0; remaining &= remaining - 1)
            {
                setBits++;
            }

            byte* earlierNode = tree;
            for (int i = 0; i < setBits - 2; i++)
            {
                earlierNode += *RightChild(earlierNode);
            }

            int offset = *RightChild(earlierNode);
            Debug.Assert(offset != 0);
            *LeftChild(newNode) = (short)(earlierNode + offset - newNode);
            *RightChild(earlierNode) = (short)(newNode - earlierNode);
            return tree;
        }

        // Finishes the current brick and those up to the address, whose brick becomes the current one.
        private static unsafe void UpdateBrickTable(
            PlanPlugsView* view, PlanPlugsState* state, byte* address, byte* plugEnd)
        {
            nuint brick = state->CurrentBrick;
            SetBrick(
                view->BrickTable,
                brick,
                state->Tree is not null ? (nint)(state->Tree - PlanBrickAddress(view, brick)) : -1);

            // The bricks that the last plug extends into refer back to its brick.
            nuint lastPlugBrick = PlanBrickOf(view, plugEnd - 1);
            nuint lastBrick = PlanBrickOf(view, address - 1);
            nint offset = 0;
            for (brick++; brick <= lastBrick; brick++)
            {
                SetBrick(view->BrickTable, brick, brick <= lastPlugBrick ? --offset : -1);
            }

            state->CurrentBrick = PlanBrickOf(view, address);
        }

        private static unsafe byte* FindNextMarked(PlanPlugsView* view, PlanPlugsState* state, byte* address)
        {
            byte* end = state->End;
            if (state->UseMarkList != 0)
            {
                byte** next = state->MarkListNext;
                while (next < state->MarkListEnd && *next <= address)
                {
                    next++;
                }

                state->MarkListNext = next;
                byte* marked = next < state->MarkListEnd && *next < end ? *next : end;
                if (view->MarkArray is not null)
                {
                    ClearMarkArrayBits(view, address, marked);
                }

                return marked;
            }

            while (address < end && !IsPlanMarked(address))
            {
                if (view->MarkArray is not null &&
                    address >= view->BackgroundSavedLowestAddress &&
                    address < view->BackgroundSavedHighestAddress)
                {
                    nuint bit = PlanMarkBitOf(address);
                    view->MarkArray[bit / 32] &= ~(1u << (int)(bit % 32));
                }

                Debug.Assert(GetObjectSize(address) > 0);
                address += (nint)AlignCompactedObjectSize(GetObjectSize(address));
            }

            Debug.Assert(address <= end);
            return address;
        }

        private static unsafe void ClearMarkArrayBits(PlanPlugsView* view, byte* start, byte* end)
        {
            if (start >= view->BackgroundSavedHighestAddress || end <= view->BackgroundSavedLowestAddress)
            {
                return;
            }

            if (start < view->BackgroundSavedLowestAddress)
            {
                start = view->BackgroundSavedLowestAddress;
            }

            nuint startBit = PlanMarkBitOf(start);
            nuint endBit = PlanMarkBitOf(Min(end, view->BackgroundSavedHighestAddress));
            nuint startWord = startBit / 32;
            nuint endWord = endBit / 32;

            // These are the bits to keep in the first and the last word.
            uint firstMask = (1u << (int)(startBit % 32)) - 1;
            uint lastMask = ~((1u << (int)(endBit % 32)) - 1);
            if (startWord == endWord)
            {
                if (startBit != endBit)
                {
                    view->MarkArray[startWord] &= firstMask | lastMask;
                }

                return;
            }

            if (startBit % 32 != 0)
            {
                view->MarkArray[startWord] &= firstMask;
                startWord++;
            }

            for (nuint word = startWord; word < endWord; word++)
            {
                view->MarkArray[word] = 0;
            }

            if (endBit % 32 != 0)
            {
                view->MarkArray[endWord] &= lastMask;
            }
        }

        private const nuint PlanMarkedBit = 1;
        private const uint PlanPinnedBit = 0x20000000;
        private const nuint PlanSpecialHeaderBits = 7;

        // The plug header is the gap, the relocation distance, the children and the object header of the plug.
        // The first three of those are what is saved.
        private static unsafe nuint PlanPlugAndGapSize => 4 * (nuint)sizeof(nuint);

        private static unsafe nuint PlanGapRelocationPairSize => 3 * (nuint)sizeof(nuint);

        private static unsafe bool IsPlanMarked(byte* objectAddress) => (*(nuint*)objectAddress & PlanMarkedBit) != 0;

        private static unsafe bool IsPlanPinned(byte* objectAddress) => (*((uint*)objectAddress - 1) & PlanPinnedBit) != 0;

        private static unsafe nuint PlanMarkBitOf(byte* address) => (nuint)address / (2 * (nuint)sizeof(nuint));

        private static unsafe short* LeftChild(byte* node) => (short*)(node - 2 * sizeof(nuint));

        private static unsafe short* RightChild(byte* node) => LeftChild(node) + 1;

        private static unsafe nuint PlanBrickOf(PlanPlugsView* view, byte* address) =>
            WalkBrickOf(view->LowestAddress, address);

        private static unsafe byte* PlanBrickAddress(PlanPlugsView* view, nuint brick) =>
            view->LowestAddress + (nint)(brick * WalkBrickSize);

        private static unsafe byte* PinnedPlugEntry(PlanPlugsView* view, nuint index) =>
            *view->MarkStackArray + (nint)(index * view->MarkSize);

        private static unsafe byte** ConsingField(PlanPlugsView* view, nuint offset) =>
            (byte**)(view->ConsingGeneration + (nint)offset);

        private static unsafe nuint* DynamicDataField(PlanPlugsView* view, int generation, nuint offset) =>
            (nuint*)(view->DynamicDataTable + (nint)((nuint)generation * view->DynamicDataSize + offset));

        private static unsafe void SetGapSize(byte* plug, nuint size)
        {
            *(nuint*)(plug - 4 * sizeof(nuint)) = size;
            *(nuint*)(plug - 3 * sizeof(nuint)) = 0;
            *(int*)(plug - 2 * sizeof(nuint)) = 0;
        }

        private static unsafe void CopyGapRelocationPair(byte* destination, byte* source)
        {
            nuint first = ((nuint*)source)[0];
            nuint second = ((nuint*)source)[1];
            nuint third = ((nuint*)source)[2];
            ((nuint*)destination)[0] = first;
            ((nuint*)destination)[1] = second;
            ((nuint*)destination)[2] = third;
        }
    }
}
