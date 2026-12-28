// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Threading;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        // What a GC thread needs for the mark phase, besides the state of the heaps.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct MarkDriverView
        {
            // The heap of this thread, and all of the heaps.
            internal HeapState* Heap;
            internal HeapState** Heaps;
            internal GlobalState* State;
            // Null for Workstation GC.
            internal JoinState* Join;
            internal MarkPhaseView* MarkView;
            internal void* ScanContext;
            // Counts what this heap promoted. Null if that isn't checked.
            internal nuint* CheckedPromotedBytes;
            internal byte* LowestAddress;
            internal int HeapCount;
            internal int HeapNumber;
            internal int IsServer;
            internal int CondemnedGeneration;
            internal int SegmentShift;
            internal uint SpinCountUnit;
        }

        // The parts of the mark phase that are still native. Corresponds to mark_step in gcpriv.h.
        private enum MarkStep
        {
            Begin = 0,
            ScanRoots = 1,
            ScanBackgroundRoots = 2,
            ScanFinalizeQueueRoots = 3,
            ScanHandles = 4,
            UpdateCardBundles = 5,
            MarkCardsSoh = 6,
            MarkCardsUoh = 7,
            Steal = 8,
            ScanDependentHandlesInitially = 9,
            UnpromotedDependentHandlesExist = 10,
            RescanDependentHandles = 11,
            GrowMarkStack = 12,
            ProcessBridgeObjects = 13,
            AfterScanRoots = 14,
            ScanShortWeakPointers = 15,
            ScanForFinalization = 16,
            WalkFReachableObjects = 17,
            EqualizePromotedBytes = 18,
            ScanWeakPointers = 19,
            SortMarkList = 20,
            ScanWeakPointersBySingleThread = 21,
        }

        // Correspond to gc_join_stage.
        private const int JoinBeginMarkPhase = 3;
        private const int JoinScanDependentHandles = 4;
        private const int JoinRescanDependentHandles = 5;
        private const int JoinNullDeadShortWeak = 7;
        private const int JoinScanFinalization = 8;
        private const int JoinNullDeadLongWeak = 9;
        private const int JoinNullDeadSyncblk = 10;
        private const int JoinUpdateCardBundle = 28;
#if FEATURE_JAVAMARSHAL
        private const int JoinBridgeProcessing = 40;
#endif

        // Correspond to ETW::GC_ROOT_KIND.
        private const int GCRootStack = 0;
        private const int GCRootFinalizeQueue = 1;
        private const int GCRootHandles = 2;
        private const int GCRootOlder = 3;
        private const int GCRootOverflow = 5;
        private const int GCRootDependentHandles = 6;
        private const int GCRootNewFinalizeQueue = 7;
        private const int GCRootSteal = 8;
        private const int GCRootBackgroundGC = 9;

        // Correspond to etw_gc_time_info.
        private const int TimeMarkSizedRef = 0;
        private const int TimeMarkRoots = 1;
        private const int TimeMarkShortWeak = 2;
        private const int TimeMarkScanFinalization = 3;
        private const int TimeMarkLongWeak = 4;
        private const int TimePlan = 5;

        // MIN_SOH_CROSS_GEN_REFS and MIN_LOH_CROSS_GEN_REFS
        private const nuint MinSohCrossGenerationReferences = 400;
        private const nuint MinLohCrossGenerationReferences = 800;

        // max_snoop_level
        private const int MaxSnoopLevel = 128;

        // What the threads of a mark phase share.
        private static class MarkPhaseShared
        {
            // Only changed while the other threads wait in a join.
            internal static bool s_steal;
            internal static ulong s_lastMarkTime;
            internal static int s_syncBlockScanned;

            // These two are latches: threads set them without synchronization, and only one thread reads or resets them, in
            // a join.
            internal static bool s_unscannedPromotions;
            internal static bool s_unpromotedHandles;

            // Set in a join from the two above.
            internal static bool s_scanRequired;
        }

        // The mark phase of a blocking GC, which each GC thread calls. Corresponds to mark_phase.
        [RuntimeExport("RhpGCHeapRunMarkPhase")]
        internal static unsafe void RhpGCHeapRunMarkPhase(MarkDriverView* view)
        {
            HeapState* heap = view->Heap;
            GlobalState* state = view->State;
            int condemnedGeneration = view->CondemnedGeneration;
            bool isServer = view->IsServer != 0;
            bool isFullGC = condemnedGeneration == MaxGeneration;
            Debug.Assert(state->Settings.Concurrent == 0);

            int lastGeneration = isFullGC ? TotalGenerationCount - 1 : condemnedGeneration;
            for (int generation = 0; generation <= lastGeneration; generation++)
            {
                DynamicData* data = DynamicDataOf(heap, generation);
                data->BeginDataSize = SizeOfRegions(
                    HeapSegmentReadWrite(GenerationOf(heap, generation)->StartSegment)) - data->Fragmentation;
                data->SurvivedSize = 0;
                data->PinnedSurvivedSize = 0;
                data->ArtificialPinnedSurvivedSize = 0;
                data->AddedPinnedSize = 0;
                data->PaddingSize = 0;
            }

            if (heap->Gen0MustClearBricks > 0)
            {
                heap->Gen0MustClearBricks--;
            }

            nuint lastPromotedBytes = 0;
            if (view->CheckedPromotedBytes is not null)
            {
                *view->CheckedPromotedBytes = 0;
            }

            heap->MarkStackTop = 0;
            heap->MarkStackBottom = 0;
            heap->MaxOverflowAddress = null;
            heap->MinOverflowAddress = (byte*)~(nuint)0;

            if (isServer)
            {
                if (isFullGC)
                {
                    for (int i = 0; i < MaxSnoopLevel; i++)
                    {
                        ((byte**)heap->MarkStackArray)[i] = null;
                    }

                    state->MarkStackBusy[(view->HeapNumber + 2) * JoinCacheLineSize / sizeof(int)] = 1;
                }

                ResetCardMarkingEnumerators(heap);
            }

            heap->SpecialSweep = 0;

            if (JoinMarkThreads(view, JoinBeginMarkPhase))
            {
                state->MaxgenSizeIncreased = 0;

                state->InformationalEventEnabled = RunMarkStep(view, MarkStep.Begin) != 0 ? (byte)1 : (byte)0;
                if (state->InformationalEventEnabled != 0)
                {
                    MarkPhaseShared.s_lastMarkTime = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
                    state->GCTimeInfo[TimeMarkSizedRef] = 0;
                }

                MarkPhaseShared.s_steal = isServer && isFullGC && GetTotalHeapSize(view) > 100 * 1024 * 1024;
                RestartMarkThreads(view);
            }

            SetUpMarkList(view);

            if (!isServer)
            {
                heap->HighestMarked = null;
                heap->LowestMarked = (byte*)~(nuint)0;
            }

            RunMarkStep(view, MarkStep.ScanRoots);
            DrainMarkQueue(view);
            FireMarkEvent(view, GCRootStack, ref lastPromotedBytes);

            if (state->GCBackgroundRunning != 0)
            {
                RunMarkStep(view, MarkStep.ScanBackgroundRoots);
                DrainMarkQueue(view);
                FireMarkEvent(view, GCRootBackgroundGC, ref lastPromotedBytes);
            }

            RunMarkStep(view, MarkStep.ScanFinalizeQueueRoots);
            DrainMarkQueue(view);
            FireMarkEvent(view, GCRootFinalizeQueue, ref lastPromotedBytes);

            RunMarkStep(view, MarkStep.ScanHandles);
            DrainMarkQueue(view);
            FireMarkEvent(view, GCRootHandles, ref lastPromotedBytes);

            if (!isFullGC)
            {
                MarkThroughOlderGenerations(view);
                FireMarkEvent(view, GCRootOlder, ref lastPromotedBytes);
            }

            if (MarkPhaseShared.s_steal)
            {
                RunMarkStep(view, MarkStep.Steal);
                FireMarkEvent(view, GCRootSteal, ref lastPromotedBytes);
            }

            // Dependent handles need to be scanned with a special algorithm (see the comment on ScanDependentHandlesServer for
            // more detail). This performs an initial scan without synchronizing with other threads or processing any mark
            // stack overflow. This is not guaranteed to complete the operation but in a common case (where there are no
            // dependent handles that are due to be collected) it optimizes away further scans. The call to
            // ScanDependentHandles cycles through more iterations if required, and also processes any mark stack overflow
            // once the dependent handle table has been fully promoted.
            RunMarkStep(view, MarkStep.ScanDependentHandlesInitially);
            ScanDependentHandles(view, isInitialScan: true);
            VerifyMarkQueueEmpty(view);
            FireMarkEvent(view, GCRootDependentHandles, ref lastPromotedBytes);

#if FEATURE_JAVAMARSHAL
            if (JoinMarkThreads(view, JoinBridgeProcessing))
            {
                RunMarkStep(view, MarkStep.ProcessBridgeObjects);
                RestartMarkThreads(view);
            }

            MarkBridgeObjects(view);
            DrainMarkQueue(view);
            // There is no root kind for these yet.
            FireMarkEvent(view, GCRootDependentHandles, ref lastPromotedBytes);
#endif

            if (JoinMarkThreads(view, JoinNullDeadShortWeak))
            {
                RecordMarkTime(state, TimeMarkRoots);
                RunMarkStep(view, MarkStep.AfterScanRoots);

                if (isServer && !isFullGC)
                {
                    // MarkThroughOlderGenerations used a reverse join.
                    RhpGCHeapReverseJoinReset(view->Join);
                }

                RestartMarkThreads(view);
            }

            if (isServer)
            {
                ResetCardMarkingEnumerators(heap);
                if (!isFullGC)
                {
                    int skipRatioSoh = GetGenerationSkipRatio(
                        Volatile.Read(ref heap->GenerationPointersSoh),
                        Volatile.Read(ref heap->EphemeralPointersSoh),
                        MinSohCrossGenerationReferences);
                    int skipRatioLoh = GetGenerationSkipRatio(
                        Volatile.Read(ref heap->GenerationPointersLoh),
                        Volatile.Read(ref heap->EphemeralPointersLoh),
                        MinLohCrossGenerationReferences);
                    heap->GenerationSkipRatio = skipRatioSoh < skipRatioLoh ? skipRatioSoh : skipRatioLoh;
                }
            }

            // Null out the target of short weak references that were not promoted.
            RunMarkStep(view, MarkStep.ScanShortWeakPointers);

            if (JoinMarkThreads(view, JoinScanFinalization))
            {
                RecordMarkTime(state, TimeMarkShortWeak);
                RestartMarkThreads(view);
            }

            nuint promotedBytesLive = GetPromotedBytes(view, heap);
            RunMarkStep(view, MarkStep.ScanForFinalization);
            DrainMarkQueue(view);
            FireMarkEvent(view, GCRootNewFinalizeQueue, ref lastPromotedBytes);
            RunMarkStep(view, MarkStep.WalkFReachableObjects);

            // Scan dependent handles again to promote any secondaries associated with primaries that were promoted for
            // finalization. As before this also processes any mark stack overflow.
            ScanDependentHandles(view, isInitialScan: false);
            VerifyMarkQueueEmpty(view);
            FireMarkEvent(view, GCRootDependentHandles, ref lastPromotedBytes);

            heap->TotalPromotedBytes = GetPromotedBytes(view, heap);

            if (JoinMarkThreads(view, JoinNullDeadLongWeak))
            {
                RecordMarkTime(state, TimeMarkScanFinalization);
                SyncPromotedBytes(view, lastGeneration);
                RunMarkStep(view, MarkStep.EqualizePromotedBytes);
                Volatile.Write(ref MarkPhaseShared.s_syncBlockScanned, 0);
                RestartMarkThreads(view);
            }

            // Null out the target of long weak references that were not promoted.
            RunMarkStep(view, MarkStep.ScanWeakPointers);

            bool scanSyncBlocks = true;
            if (isServer)
            {
                RunMarkStep(view, MarkStep.SortMarkList);

                // The first thread to finish sorting scans the sync block cache.
                scanSyncBlocks = Volatile.Read(ref MarkPhaseShared.s_syncBlockScanned) == 0 &&
                    Interlocked.Increment(ref MarkPhaseShared.s_syncBlockScanned) == 1;
            }

            if (scanSyncBlocks)
            {
                RunMarkStep(view, MarkStep.ScanWeakPointersBySingleThread);
            }

            if (JoinMarkThreads(view, JoinNullDeadSyncblk))
            {
                RecordMarkTime(state, TimeMarkLongWeak);
                if (state->GCTimeInfo is not null)
                {
                    state->GCTimeInfo[TimePlan] = MarkPhaseShared.s_lastMarkTime;
                }

                if (state->Settings.Promotion == 0)
                {
                    state->Settings.Promotion = DecideOnPromotion(view) ? 1 : 0;
                }

                RestartMarkThreads(view);
            }

            heap->FinalizationPromotedBytes = heap->TotalPromotedBytes - promotedBytesLive;
            VerifyMarkQueueEmpty(view);
        }

        private static unsafe Generation* GenerationOf(HeapState* heap, int generation) =>
            (Generation*)&heap->Generations + generation;

        private static unsafe DynamicData* DynamicDataOf(HeapState* heap, int generation) =>
            (DynamicData*)&heap->DynamicData + generation;

        private static unsafe nuint RunMarkStep(MarkDriverView* view, MarkStep step, HeapState* otherHeap = null)
        {
            return InternalCalls.RhpGCHeapMarkStep(
                view->Heap,
                (int)step,
                view->CondemnedGeneration,
                view->ScanContext,
                otherHeap);
        }

        // Returns true on the thread that has to do the work which the other threads wait for, and then to call
        // RestartMarkThreads.
        private static unsafe bool JoinMarkThreads(MarkDriverView* view, int joinId)
        {
            JoinState* join = view->Join;
            if (join is null)
            {
                return true;
            }

            RhpGCHeapJoin(join, view->HeapNumber, joinId, view->SpinCountUnit);
            return Volatile.Read(ref join->Wait.Joined) != 0;
        }

        private static unsafe void RestartMarkThreads(MarkDriverView* view)
        {
            if (view->Join is not null)
            {
                RhpGCHeapJoinRestart(view->Join);
            }
        }

        private static unsafe void DrainMarkQueue(MarkDriverView* view) => RhpGCHeapDrainMarkQueue(view->MarkView);

        [System.Diagnostics.Conditional("DEBUG")]
        private static unsafe void VerifyMarkQueueEmpty(MarkDriverView* view)
        {
            MarkPhaseView* markView = view->MarkView;
            for (int i = 0; i < markView->MarkQueueSlotCount; i++)
            {
                Debug.Assert(markView->Heaps->MarkQueueSlots[i] is null);
            }
        }

        // Corresponds to reset_card_marking_enumerators.
        private static unsafe void ResetCardMarkingEnumerators(HeapState* heap)
        {
            // Incrementing this yields 0 as the first index.
            Volatile.Write(ref heap->CardMarkChunkIndexSoh, uint.MaxValue);
            Volatile.Write(ref heap->CardMarkDoneSoh, 0);
            Volatile.Write(ref heap->CardMarkChunkIndexLoh, uint.MaxValue);
            Volatile.Write(ref heap->CardMarkChunkIndexPoh, uint.MaxValue);
            Volatile.Write(ref heap->CardMarkDoneUoh, 0);
        }

        private static int GetGenerationSkipRatio(nuint generationPointers, nuint ephemeralPointers, nuint minEphemeralPointers)
        {
            return ephemeralPointers > minEphemeralPointers ?
                (int)(((float)generationPointers / (float)ephemeralPointers) * 100) :
                100;
        }

        private static unsafe nuint SizeOfRegions(HeapSegment* region)
        {
            nuint size = 0;
            for (; region is not null; region = region->Next)
            {
                size += (nuint)(region->Allocated - region->Mem);
            }

            return size;
        }

        // Corresponds to get_total_heap_size.
        private static unsafe nuint GetTotalHeapSize(MarkDriverView* view)
        {
            nuint size = 0;
            for (int i = 0; i < view->HeapCount; i++)
            {
                for (int generation = 0; generation < TotalGenerationCount; generation++)
                {
                    size += SizeOfRegions(HeapSegmentInRange(GenerationOf(view->Heaps[i], generation)->StartSegment));
                }
            }

            return size;
        }

        // Takes the part of this heap from the mark lists and the arrays per region.
        private static unsafe void SetUpMarkList(MarkDriverView* view)
        {
            HeapState* heap = view->Heap;
            GlobalState* state = view->State;
            bool isServer = view->IsServer != 0;
            Debug.Assert(state->MarkList is not null);

            byte** markList = state->MarkList;
            if (isServer)
            {
                // All of the threads write the same value.
                nuint markListSize = state->MarkListTotalSize / (nuint)view->HeapCount;
                state->MarkListSize = markListSize;
                markList += (nint)((nuint)view->HeapNumber * markListSize);
            }

            heap->MarkList = markList;
            heap->MarkListIndex = markList;

            // Full GCs don't use the mark list, because it is likely to overflow.
            heap->MarkListEnd = view->CondemnedGeneration < MaxGeneration ?
                markList + (nint)(state->MarkListSize - 1) :
                markList;

            if (state->MarkListPiece is not null)
            {
                // Each heap has two arrays with an element per region.
                nuint pieceSize = state->MarkListPieceSize;
                byte*** pieces = state->MarkListPiece + (nint)((nuint)view->HeapNumber * 2 * pieceSize);
                if (isServer)
                {
                    heap->MarkListPieceStart = pieces;
                    heap->MarkListPieceEnd = pieces + (nint)pieceSize;
                }

                // Marking uses the same memory for these. It doesn't need the pieces until they are gathered.
                nuint* survived = (nuint*)pieces;
                nuint* oldCardSurvived = survived + (nint)pieceSize;
                heap->SurvivedPerRegion = survived;
                heap->OldCardSurvivedPerRegion = oldCardSurvived;
                nuint regionCount = state->RegionCount;
                for (nuint i = 0; i < regionCount; i++)
                {
                    survived[i] = 0;
                    oldCardSurvived[i] = 0;
                }
            }
            else
            {
                if (isServer)
                {
                    // Disable the use of the mark list.
                    heap->MarkListPieceStart = null;
                    heap->MarkListPieceEnd = null;
                    heap->MarkListEnd = markList;
                }

                heap->SurvivedPerRegion = null;
                heap->OldCardSurvivedPerRegion = null;
            }
        }

        // Marks the objects that the older generations refer to, which the cards tell.
        private static unsafe void MarkThroughOlderGenerations(MarkDriverView* view)
        {
            HeapState* heap = view->Heap;

            // Remember what has survived before the cards are marked through.
            nuint* survived = heap->SurvivedPerRegion;
            nuint* oldCardSurvived = heap->OldCardSurvivedPerRegion;
            nuint regionCount = view->State->RegionCount;
            if (survived is not null)
            {
                for (nuint i = 0; i < regionCount; i++)
                {
                    oldCardSurvived[i] = survived[i];
                }
            }

            if (view->IsServer != 0)
            {
                Volatile.Write(ref heap->EphemeralPointersSoh, 0);
                Volatile.Write(ref heap->GenerationPointersSoh, 0);
                Volatile.Write(ref heap->EphemeralPointersLoh, 0);
                Volatile.Write(ref heap->GenerationPointersLoh, 0);

                if (RhpGCHeapReverseJoin(view->Join, view->HeapNumber, JoinUpdateCardBundle, view->SpinCountUnit) != 0)
                {
                    RunMarkStep(view, MarkStep.UpdateCardBundles);
                    RhpGCHeapReverseJoinRestart(view->Join);
                }

                // Mark through the cards of this heap, and then help the other heaps that aren't done.
                MarkThroughCardsUnlessDone(view, heap);
                for (int i = 0; i < view->HeapCount; i++)
                {
                    MarkThroughCardsUnlessDone(view, view->Heaps[(i + view->HeapNumber) % view->HeapCount]);
                }
            }
            else
            {
                RunMarkStep(view, MarkStep.UpdateCardBundles);
                RunMarkStep(view, MarkStep.MarkCardsSoh, heap);
                RunMarkStep(view, MarkStep.MarkCardsUoh, heap);
            }

            DrainMarkQueue(view);

            if (survived is not null)
            {
                UpdateOldCardSurvived(survived, oldCardSurvived, regionCount);
            }
        }

        private static unsafe void MarkThroughCardsUnlessDone(MarkDriverView* view, HeapState* heap)
        {
            if (Volatile.Read(ref heap->CardMarkDoneSoh) == 0)
            {
                RunMarkStep(view, MarkStep.MarkCardsSoh, heap);
                Volatile.Write(ref heap->CardMarkDoneSoh, 1);
            }

            if (Volatile.Read(ref heap->CardMarkDoneUoh) == 0)
            {
                RunMarkStep(view, MarkStep.MarkCardsUoh, heap);
                Volatile.Write(ref heap->CardMarkDoneUoh, 1);
            }
        }

#if FEATURE_JAVAMARSHAL
        // Each thread marks an equal part of the bridge objects, and the last one also marks the remainder.
        private static unsafe void MarkBridgeObjects(MarkDriverView* view)
        {
            GlobalState* state = view->State;
            nuint count = state->GlobalBridgeObjectCount;
            nuint countPerHeap = count / (nuint)view->HeapCount;
            nuint start = (nuint)view->HeapNumber * countPerHeap;
            nuint end = view->HeapNumber == view->HeapCount - 1 ? count : start + countPerHeap;
            for (nuint i = start; i < end; i++)
            {
                RhpGCHeapMarkRoot(view->MarkView, state->GlobalBridgeList[i]);
            }
        }
#endif

        // Scanning for promotion for dependent handles needs special handling. Because the primary holds a strong reference
        // to the secondary (when the primary itself is reachable) and this can cause a cascading series of promotions (the
        // secondary of one handle is or promotes the primary of another) the promotion scan might need to be performed
        // multiple times. This also processes any mark stack overflow.
        private static unsafe void ScanDependentHandles(MarkDriverView* view, bool isInitialScan)
        {
            if (view->IsServer != 0)
            {
                ScanDependentHandlesServer(view, isInitialScan);
                return;
            }

            // There may have been object promotions before this.
            bool unscannedPromotions = true;

            // Loop until there are either no more dependent handles that can have their secondary promoted or a scan didn't
            // promote anything new.
            while (RunMarkStep(view, MarkStep.UnpromotedDependentHandlesExist) != 0 && unscannedPromotions)
            {
                // Scanning dependent handles relies on all previous object promotions being visible. If there was an overflow
                // then additional objects now appear to be promoted.
                unscannedPromotions = ProcessMarkOverflow(view);
                VerifyMarkQueueEmpty(view);

                if (RunMarkStep(view, MarkStep.RescanDependentHandles) != 0)
                {
                    unscannedPromotions = true;
                }
            }

            // Process any mark stack overflow that may have resulted from scanning handles (or that occurred before this, if
            // there was no need to scan any handles at all).
            ProcessMarkOverflow(view);
        }

        // Keeps the GC threads synchronized: all of them have to join the same number of times.
        private static unsafe void ScanDependentHandlesServer(MarkDriverView* view, bool isInitialScan)
        {
            // There may have been object promotions before this.
            Volatile.Write(ref MarkPhaseShared.s_unscannedPromotions, true);

            while (true)
            {
                // A thread needs to rescan its portion of the dependent handle table if both of these apply:
                //  1) At least one (arbitrary) object might have been promoted since the last scan, because it could be the
                //     primary of one of the handles. s_unscannedPromotions says this.
                //  2) The table for this thread has at least one handle with a secondary that isn't promoted yet. This is
                //     tracked per thread, and collected in s_unpromotedHandles.
                // The threads race to set these, so they can only be read in the join.
                if (RunMarkStep(view, MarkStep.UnpromotedDependentHandlesExist) != 0)
                {
                    Volatile.Write(ref MarkPhaseShared.s_unpromotedHandles, true);
                }

                DrainMarkQueue(view);

                if (JoinMarkThreads(view, JoinScanDependentHandles))
                {
                    bool scanRequired = Volatile.Read(ref MarkPhaseShared.s_unscannedPromotions) &&
                        Volatile.Read(ref MarkPhaseShared.s_unpromotedHandles);
                    Volatile.Write(ref MarkPhaseShared.s_scanRequired, scanRequired);
                    Volatile.Write(ref MarkPhaseShared.s_unscannedPromotions, false);
                    Volatile.Write(ref MarkPhaseShared.s_unpromotedHandles, false);

                    if (!scanRequired && !isInitialScan)
                    {
                        // Reconcile all mark overflow ranges across the heaps. This can help load balance if some of the heaps
                        // have an abnormally large workload.
                        byte* maxOverflow = null;
                        byte* minOverflow = (byte*)~(nuint)0;
                        for (int i = 0; i < view->HeapCount; i++)
                        {
                            maxOverflow = Max(maxOverflow, view->Heaps[i]->MaxOverflowAddress);
                            minOverflow = Min(minOverflow, view->Heaps[i]->MinOverflowAddress);
                        }

                        for (int i = 0; i < view->HeapCount; i++)
                        {
                            view->Heaps[i]->MaxOverflowAddress = maxOverflow;
                            view->Heaps[i]->MinOverflowAddress = minOverflow;
                        }
                    }

                    RestartMarkThreads(view);
                }

                // Scanning dependent handles relies on all previous object promotions being visible. It's fine to set the flag
                // even if the loop is about to end, because the next call starts by setting it.
                if (ProcessMarkOverflow(view))
                {
                    Volatile.Write(ref MarkPhaseShared.s_unscannedPromotions, true);
                }

                if (!Volatile.Read(ref MarkPhaseShared.s_scanRequired))
                {
                    break;
                }

                // All mark stack overflows have to be processed before any thread scans its handles, because that could miss
                // the promotion of some primary objects otherwise.
                if (JoinMarkThreads(view, JoinRescanDependentHandles))
                {
                    RestartMarkThreads(view);
                }

                if (RunMarkStep(view, MarkStep.UnpromotedDependentHandlesExist) != 0 &&
                    RunMarkStep(view, MarkStep.RescanDependentHandles) != 0)
                {
                    Volatile.Write(ref MarkPhaseShared.s_unscannedPromotions, true);
                }
            }
        }

        // Marks through the objects that didn't fit in the mark stack. Returns true if there was an overflow.
        private static unsafe bool ProcessMarkOverflow(MarkDriverView* view)
        {
            HeapState* heap = view->Heap;
            nuint lastPromotedBytes = GetPromotedBytes(view, heap);
            bool overflow = false;
            while (true)
            {
                DrainMarkQueue(view);
                byte* minAddress = heap->MinOverflowAddress;
                byte* maxAddress = heap->MaxOverflowAddress;
                if (maxAddress is null && minAddress == (byte*)~(nuint)0)
                {
                    break;
                }

                overflow = true;
                RunMarkStep(view, MarkStep.GrowMarkStack);
                heap->MaxOverflowAddress = null;
                heap->MinOverflowAddress = (byte*)~(nuint)0;

                int generationLimit = view->CondemnedGeneration == MaxGeneration ?
                    TotalGenerationCount :
                    view->CondemnedGeneration + 1;
                nuint objectCount = 0;
                for (int i = 0; i < view->HeapCount; i++)
                {
                    HeapState* otherHeap = view->Heaps[(view->HeapNumber + i) % view->HeapCount];
                    for (int generation = 0; generation < generationLimit; generation++)
                    {
                        HeapSegment* region = HeapSegmentInRange(GenerationOf(otherHeap, generation)->StartSegment);
                        Debug.Assert(region is not null);
                        objectCount += RhpGCHeapMarkThroughOverflow(view->MarkView, region, minAddress, maxAddress);
                    }
                }

                Debug.Assert(view->IsServer != 0 || objectCount > 0);
            }

            if (GetPromotedBytes(view, heap) != lastPromotedBytes)
            {
                FireMarkEvent(view, GCRootOverflow, ref lastPromotedBytes);
            }

            return overflow;
        }

        // Corresponds to get_promoted_bytes.
        private static unsafe nuint GetPromotedBytes(MarkDriverView* view, HeapState* heap)
        {
            nuint* survived = heap->SurvivedPerRegion;
            if (survived is null)
            {
                return 0;
            }

            nuint promoted = 0;
            nuint regionCount = view->State->RegionCount;
            for (nuint i = 0; i < regionCount; i++)
            {
                promoted += survived[i];
            }

            Debug.Assert(view->CheckedPromotedBytes is null || *view->CheckedPromotedBytes == promoted);
            return promoted;
        }

        // Fires an event with what this heap has promoted since the last one.
        private static unsafe void FireMarkEvent(MarkDriverView* view, int rootKind, ref nuint lastPromotedBytes)
        {
            if (view->State->InformationalEventEnabled != 0)
            {
                nuint promotedBytes = GetPromotedBytes(view, view->Heap);
                InternalCalls.RhpGCHeapFireMark(view->HeapNumber, rootKind, promotedBytes - lastPromotedBytes);
                lastPromotedBytes = promotedBytes;
            }
        }

        // Corresponds to record_mark_time.
        private static unsafe void RecordMarkTime(GlobalState* state, int timeKind)
        {
            if (state->InformationalEventEnabled != 0)
            {
                ulong currentTime = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
                ulong elapsed = currentTime - MarkPhaseShared.s_lastMarkTime;
                state->GCTimeInfo[timeKind] = elapsed < uint.MaxValue ? elapsed : uint.MaxValue;
                MarkPhaseShared.s_lastMarkTime = currentTime;
            }
        }

        // Adds up what all the GC threads promoted in each region. SortMarkList reuses the memory of these counts.
        // Corresponds to sync_promoted_bytes.
        private static unsafe void SyncPromotedBytes(MarkDriverView* view, int lastGeneration)
        {
            nuint lowestRegion = (nuint)view->LowestAddress >> view->SegmentShift;
            for (int i = 0; i < view->HeapCount; i++)
            {
                for (int generation = lastGeneration; generation >= 0; generation--)
                {
                    HeapSegment* region = HeapSegmentReadWrite(GenerationOf(view->Heaps[i], generation)->StartSegment);
                    for (; region is not null; region = region->Next)
                    {
                        nuint regionIndex = ((nuint)region->Mem >> view->SegmentShift) - lowestRegion;
                        nuint survived = 0;
                        nuint oldCardSurvived = 0;
                        for (int j = 0; j < view->HeapCount; j++)
                        {
                            survived += view->Heaps[j]->SurvivedPerRegion[regionIndex];
                            oldCardSurvived += view->Heaps[j]->OldCardSurvivedPerRegion[regionIndex];
                        }

                        region->Survived = survived;
                        region->OldCardSurvived = unchecked((int)oldCardSurvived);
                    }
                }
            }
        }

        // Corresponds to decide_on_promotion_surv.
        private static unsafe bool DecideOnPromotion(MarkDriverView* view)
        {
            double factor = view->IsServer != 0 ? 0.1 : 0.06;
            nuint threshold = 0;
            for (int generation = 0; generation <= view->CondemnedGeneration; generation++)
            {
                nuint minSize = DynamicDataOf(view->Heap, generation)->MinSize;
                threshold += (nuint)((double)(minSize * (nuint)(generation + 1)) * factor);
            }

            int olderGeneration = view->State->Settings.CondemnedGeneration + 1;
            if (olderGeneration > MaxGeneration)
            {
                olderGeneration = MaxGeneration;
            }

            for (int i = 0; i < view->HeapCount; i++)
            {
                DynamicData* data = DynamicDataOf(view->Heaps[i], olderGeneration);
                nuint olderGenerationSize = unchecked(
                    data->CurrentSize + (data->DesiredAllocation - (nuint)data->NewAllocation));
                if (threshold > olderGenerationSize || view->Heaps[i]->TotalPromotedBytes > threshold)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
