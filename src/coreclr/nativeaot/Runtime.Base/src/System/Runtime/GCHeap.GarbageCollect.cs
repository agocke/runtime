// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // The decisions that garbage_collect makes for all heaps, and what do_pre_gc and do_post_gc record about a GC.
    internal static partial class RuntimeExports
    {
        // gc_condemn_reason_condition
        private const int CondemnConditionMaxGenerationHighFragmentation = 7;
        private const int CondemnConditionJoinedAvoidUnproductive = 17;
        private const int CondemnConditionJoinedProvisionalInducedFullGC = 18;
        private const int CondemnConditionJoinedProvisionalAllocLoh = 19;
        private const int CondemnConditionJoinedGen1InProvisionalMode = 20;
        private const int CondemnConditionJoinedLimitBeforeOom = 21;
        private const int CondemnConditionJoinedLimitLohFragmentation = 22;
        private const int CondemnConditionJoinedLimitLohReclaim = 23;
        private const int CondemnConditionJoinedAggressive = 30;

        private const int GcReasonOutOfSpaceSoh = 5;
        private const int GcReasonProvisionalFullGC = 12;

        // The indices of full_gc_counts, see gc_type.
        private const int GcTypeBlocking = 1;
        private const int GcTypeBackground = 2;

        // What RhpGCHeapGetTotalGenerationSpace returns, see total_generation_space.
        private const int TotalSpaceSize = 0;
        private const int TotalSpaceFragmentation = 1;
        private const int TotalSpaceEstimatedReclaim = 2;

        // Corresponds to gc_mechanisms.
        [StructLayout(LayoutKind.Sequential)]
        internal struct GcMechanisms
        {
            internal nuint GcIndex;
            internal int CondemnedGeneration;
            internal int Promotion;
            internal int Compaction;
            internal int LohCompaction;
            internal int HeapExpansion;
            internal uint Concurrent;
            internal int Demotion;
            internal int CardBundles;
            internal int Gen0ReductionCount;
            internal int ShouldLockElevation;
            internal int ElevationLockedCount;
            internal int ElevationReduced;
            internal int MinimalGC;
            internal int Reason;
            internal int PauseMode;
            internal int FoundFinalizers;
            internal int Background;
            internal int BackgroundState;
            internal uint EntryMemoryLoad;
            internal ulong EntryAvailablePhysicalMemory;
            internal uint ExitMemoryLoad;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct CondemnDecisionsView
        {
            internal byte** Heaps;
            internal nuint OffsetCondemnedGeneration;
            internal nuint OffsetElevationRequested;
            internal nuint OffsetBlockingCollection;
            internal int HeapCount;
            internal int CondemnedGeneration;
            internal int EvaluateElevation;
            internal int BlockingCollection;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct JoinedCondemnView
        {
            internal GcMechanisms* Settings;
            // Null if LastGCBeforeOom is already set.
            internal byte** Heaps;
            internal nuint OffsetLastGCBeforeOom;
            internal nuint TotalCommitted;
            internal nuint HeapHardLimit;
            internal int HeapCount;
            internal int LastGCBeforeOom;
            internal int ProvisionalMode;
            internal int ConserveMemorySetting;
            internal int BackgroundRunning;
            // Set if the heap count changed, which needs a background GC to rebuild the free lists.
            internal int BackgroundGCForRethreading;
            internal int InitialGen2;
            internal int BlockingCollection;
            internal uint ReasonConditions;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct GcInfoView
        {
            internal GcMechanisms* Settings;
            internal LastRecordedGcInfo* Info;
            internal ulong* TotalSuspendedTime;
            internal ulong StartTime;
            internal ulong EndTime;
            internal ulong SuspendedStartTime;
            internal ulong ProcessStartTime;
            internal nuint TotalCommitted;
            internal nuint Promoted;
            internal nuint PinnedObjects;
            internal nuint FinalizePromotedObjects;
            internal nuint HeapSize;
            internal nuint Fragmentation;
            // Set if the GC is the one that is done before a background GC.
            internal int BackgroundInitialized;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct ProvisionalModeView
        {
            internal GcMechanisms* Settings;
            // Null if the generations and the dynamic data aren't in the heaps.
            internal byte** Heaps;
            internal byte* Generations;
            internal DynamicData* DynamicData;
            internal nuint OffsetGenerations;
            internal nuint OffsetDynamicData;
            internal nuint GenerationSize;
            internal nuint OffsetStartRegion;
            internal nuint TotalHeapSize;
            internal nuint FullCompactingGCCount;
            internal nuint TriggeredGCCount;
            internal nuint OffGCCount;
            internal nuint TriggeredCount;
            // Only used for stress.
            internal ulong Random;
            internal int HeapCount;
            internal uint HighMemoryLoadThreshold;
            internal int Stress;
            internal int ProvisionalMode;
        }

        // Part of init_records
        [RuntimeExport("RhpGCHeapRecordSizesBeforeGC")]
        internal static unsafe void RhpGCHeapRecordSizesBeforeGC(GenerationAccountingView* view, int generationCount)
        {
            for (int i = 0; i < generationCount; i++)
            {
                GenerationRecord* record = view->Records + i;
                record->SizeBefore = RegionsSize(view, i);
                record->FreeListSpaceBefore = *GenerationField(view, i, view->OffsetFreeListSpace);
                record->FreeObjectSpaceBefore = *GenerationField(view, i, view->OffsetFreeObjectSpace);
            }
        }

        // Merges what the heaps decided in generation_to_condemn.
        [RuntimeExport("RhpGCHeapMergeCondemnDecisions")]
        internal static unsafe void RhpGCHeapMergeCondemnDecisions(CondemnDecisionsView* view)
        {
            int condemnedGeneration = 0;
            bool evaluateElevation = true;
            bool blockingCollection = false;
            for (int i = 0; i < view->HeapCount; i++)
            {
                byte* heap = view->Heaps[i];
                int heapGeneration = *(int*)(heap + (nint)view->OffsetCondemnedGeneration);
                if (condemnedGeneration < heapGeneration)
                {
                    condemnedGeneration = heapGeneration;
                }

                evaluateElevation &= *(int*)(heap + (nint)view->OffsetElevationRequested) != 0;
                blockingCollection |= *(int*)(heap + (nint)view->OffsetBlockingCollection) != 0;
            }

            view->CondemnedGeneration = condemnedGeneration;
            view->EvaluateElevation = evaluateElevation ? 1 : 0;
            view->BlockingCollection = blockingCollection ? 1 : 0;
        }

        // joined_generation_to_condemn
        [RuntimeExport("RhpGCHeapJoinedGenerationToCondemn")]
        internal static unsafe int RhpGCHeapJoinedGenerationToCondemn(
            JoinedCondemnView* view, int evaluateElevation, int initialGeneration, int currentGeneration)
        {
            GcMechanisms* settings = view->Settings;
            int n = currentGeneration;
            bool lastGCBeforeOom = view->LastGCBeforeOom != 0;
            if (view->Heaps is not null)
            {
                for (int i = 0; i < view->HeapCount && !lastGCBeforeOom; i++)
                {
                    lastGCBeforeOom = *(int*)(view->Heaps[i] + (nint)view->OffsetLastGCBeforeOom) != 0;
                }
            }

            Debug.Assert(!lastGCBeforeOom || settings->PauseMode == PauseLowLatency || view->BlockingCollection != 0);

            if (evaluateElevation != 0 && n == MaxGeneration)
            {
                if (settings->ShouldLockElevation != 0)
                {
                    settings->ElevationLockedCount++;
                    if (settings->ElevationLockedCount == 6)
                    {
                        settings->ElevationLockedCount = 0;
                    }
                    else
                    {
                        n = MaxGeneration - 1;
                        CondemnSetCondition(ref view->ReasonConditions, CondemnConditionJoinedAvoidUnproductive);
                        settings->ElevationReduced = 1;
                    }
                }
                else
                {
                    settings->ElevationLockedCount = 0;
                }
            }
            else
            {
                settings->ShouldLockElevation = 0;
                settings->ElevationLockedCount = 0;
            }

            if (view->ProvisionalMode != 0 && n == MaxGeneration)
            {
                n = CondemnInProvisionalMode(view, initialGeneration, lastGCBeforeOom);
            }

            if (view->HeapHardLimit != 0 && ShouldCompactForHardLimit(view, lastGCBeforeOom))
            {
                n = MaxGeneration;
                view->BlockingCollection = 1;
                settings->LohCompaction = 1;
            }

            if (view->ConserveMemorySetting != 0 && n == MaxGeneration)
            {
                CheckConserveMemory(view);
            }

            if (settings->Reason == GcReasonInducedAggressive)
            {
                CondemnSetCondition(ref view->ReasonConditions, CondemnConditionJoinedAggressive);
                settings->LohCompaction = 1;
            }

            n = InternalCalls.RhpGCHeapServoTuneCondemnedGeneration(n, &view->BlockingCollection, &view->ReasonConditions);

            if (n == MaxGeneration && view->BlockingCollection == 0)
            {
                // If we are doing a gen2 we should reset elevation regardless and let the gen2 decide if we should lock
                // again, or in the background GC case by design we will not retract gen1 start.
                settings->ShouldLockElevation = 0;
                settings->ElevationLockedCount = 0;
            }

            if (view->BackgroundGCForRethreading != 0)
            {
                if (view->BackgroundRunning != 0)
                {
                    // The gen2 free lists weren't changed when the heap count changed, so some heaps could have none at
                    // all, which means a gen1 GC during this background GC would increase the gen2 size. We chose to
                    // prioritize not increasing it, so gen1 GCs are disallowed.
                    n = 0;
                }
                else if (n != MaxGeneration || view->BlockingCollection == 0)
                {
                    // A blocking gen2 GC would also build up new gen2 free lists, otherwise trigger a background GC.
                    n = MaxGeneration;
                }
            }
            else if (n == MaxGeneration && view->BackgroundRunning != 0)
            {
                n = MaxGeneration - 1;
            }

            if (view->InitialGen2 != 0)
            {
                Debug.Assert(view->BackgroundGCForRethreading == 0);
                Debug.Assert(view->BackgroundRunning == 0);
                if (n != MaxGeneration)
                {
                    n = MaxGeneration;
                    view->BlockingCollection = 0;
                }
            }

            return n;
        }

        private static unsafe int CondemnInProvisionalMode(
            JoinedCondemnView* view, int initialGeneration, bool lastGCBeforeOom)
        {
            // There are a few cases where we should not reduce the generation.
            if (initialGeneration == MaxGeneration || view->Settings->Reason == GcReasonAllocLoh)
            {
                // If we are doing a full GC in the provisional mode, we always make it blocking because we don't want to
                // get into a situation where foreground GCs are asking for a compacting full GC right away and not
                // getting it.
                CondemnSetCondition(ref view->ReasonConditions, initialGeneration == MaxGeneration
                    ? CondemnConditionJoinedProvisionalInducedFullGC
                    : CondemnConditionJoinedProvisionalAllocLoh);
                view->BlockingCollection = 1;
                return MaxGeneration;
            }

            if (lastGCBeforeOom)
            {
                Debug.Assert(view->BlockingCollection != 0);
                return MaxGeneration;
            }

            CondemnSetCondition(ref view->ReasonConditions, CondemnConditionJoinedGen1InProvisionalMode);
            return MaxGeneration - 1;
        }

        private static unsafe bool ShouldCompactForHardLimit(JoinedCondemnView* view, bool lastGCBeforeOom)
        {
            if (lastGCBeforeOom)
            {
                CondemnSetCondition(ref view->ReasonConditions, CondemnConditionJoinedLimitBeforeOom);
                return true;
            }

            // If we have already consumed 90% of the limit, we should check to see if we should compact LOH.
            if (unchecked((ulong)view->TotalCommitted * 10) < unchecked((ulong)view->HeapHardLimit * 9))
            {
                return false;
            }

            // If the LOH fragmentation is >= 1/8 it's worth compacting it.
            nuint threshold = view->HeapHardLimit / 8;
            if (InternalCalls.RhpGCHeapGetTotalGenerationSpace(MaxGeneration + 1, TotalSpaceFragmentation) >= threshold)
            {
                CondemnSetCondition(ref view->ReasonConditions, CondemnConditionJoinedLimitLohFragmentation);
                return true;
            }

            // If there's not much fragmentation but it looks like it'll be productive to collect LOH, do that.
            if (InternalCalls.RhpGCHeapGetTotalGenerationSpace(MaxGeneration + 1, TotalSpaceEstimatedReclaim) >= threshold)
            {
                CondemnSetCondition(ref view->ReasonConditions, CondemnConditionJoinedLimitLohReclaim);
                return true;
            }

            return false;
        }

        private static unsafe void CheckConserveMemory(JoinedCondemnView* view)
        {
            float fragmentationLimit = 1.0f - view->ConserveMemorySetting / 10.0f;
            nuint lohSize = InternalCalls.RhpGCHeapGetTotalGenerationSpace(MaxGeneration + 1, TotalSpaceSize);
            nuint gen2Size = InternalCalls.RhpGCHeapGetTotalGenerationSpace(MaxGeneration, TotalSpaceSize);
            float lohRatio = 0.0f;
            float combinedRatio = 0.0f;
            if (lohSize != 0)
            {
                nuint lohFragmentation =
                    InternalCalls.RhpGCHeapGetTotalGenerationSpace(MaxGeneration + 1, TotalSpaceFragmentation);
                nuint gen2Fragmentation =
                    InternalCalls.RhpGCHeapGetTotalGenerationSpace(MaxGeneration, TotalSpaceFragmentation);
                lohRatio = (float)lohFragmentation / (float)lohSize;
                combinedRatio = (float)(gen2Fragmentation + lohFragmentation) / (float)(gen2Size + lohSize);
            }

            if (combinedRatio > fragmentationLimit)
            {
                CondemnSetCondition(ref view->ReasonConditions, CondemnConditionMaxGenerationHighFragmentation);
                view->BlockingCollection = 1;
                if (lohRatio > fragmentationLimit)
                {
                    view->Settings->LohCompaction = 1;
                }
            }
        }

        // check_for_ephemeral_alloc. Returns which generation has to be collected before a background GC, or -1.
        [RuntimeExport("RhpGCHeapCheckForEphemeralAllocation")]
        internal static unsafe int RhpGCHeapCheckForEphemeralAllocation(
            byte** heaps, DynamicData* dynamicData, nuint offsetDynamicData, int heapCount, int reason)
        {
            if (reason == GcReasonOutOfSpaceSoh)
            {
                return MaxGeneration - 1;
            }

            int generation = -1;
            for (int heap = 0; heap < heapCount; heap++)
            {
                DynamicData* dd = heaps is null ? dynamicData : (DynamicData*)(heaps[heap] + (nint)offsetDynamicData);
                for (int i = 0; i < MaxGeneration && dd[i].NewAllocation <= 0; i++)
                {
                    if (generation < i)
                    {
                        generation = i;
                    }
                }
            }

            return generation;
        }

        // Part of do_pre_gc
        [RuntimeExport("RhpGCHeapCountGC")]
        internal static unsafe void RhpGCHeapCountGC(
            GcMechanisms* settings, nuint* fullGCCounts, nuint* ephemeralForegroundGCCounts)
        {
            if (settings->Concurrent != 0)
            {
                fullGCCounts[GcTypeBackground]++;
            }
            else if (settings->CondemnedGeneration == MaxGeneration)
            {
                fullGCCounts[GcTypeBlocking]++;
            }
            else if (settings->Background != 0)
            {
                ephemeralForegroundGCCounts[settings->CondemnedGeneration]++;
            }
        }

        // Records what GC.GetGCMemoryInfo returns, except for the data of the generations. Part of do_post_gc.
        [RuntimeExport("RhpGCHeapRecordGCInfo")]
        internal static unsafe void RhpGCHeapRecordGCInfo(GcInfoView* view)
        {
            GcMechanisms* settings = view->Settings;
            LastRecordedGcInfo* info = view->Info;
            if (settings->Concurrent != 0)
            {
                // do_pre_gc set the index.
                Debug.Assert(info->Index == settings->GcIndex);
            }
            else
            {
                info->Index = settings->GcIndex;
            }

            info->TotalCommitted = view->TotalCommitted;
            info->Promoted = view->Promoted;
            info->PinnedObjects = view->PinnedObjects;
            info->FinalizePromotedObjects = view->FinalizePromotedObjects;
            if (settings->Concurrent == 0)
            {
                // If it's a normal blocking GC with its own SuspendEE, we simply get the elapsed time recorded and add the
                // time between SuspendEE start and GC start.
                nuint pauseDuration = unchecked((nuint)(view->EndTime - view->StartTime));
                if (view->BackgroundInitialized == 0 && settings->Reason != GcReasonProvisionalFullGC)
                {
                    pauseDuration = unchecked(pauseDuration + (nuint)(view->StartTime - view->SuspendedStartTime));
                }

                info->PauseDuration0 = pauseDuration;
                info->PauseDuration1 = 0;
                *view->TotalSuspendedTime += pauseDuration;
            }

            ulong processTime = unchecked(view->EndTime - view->ProcessStartTime);
            info->PausePercentage = processTime != 0
                ? (float)((double)*view->TotalSuspendedTime / (double)processTime * 100.0)
                : 0;
            info->HeapSize = view->HeapSize;
            info->Fragmentation = view->Fragmentation;
            if (settings->ExitMemoryLoad != 0)
            {
                info->MemoryLoad = settings->ExitMemoryLoad;
            }
            else if (settings->EntryMemoryLoad != 0)
            {
                info->MemoryLoad = settings->EntryMemoryLoad;
            }

            info->CondemnedGeneration = (byte)settings->CondemnedGeneration;
            info->Compaction = settings->Compaction != 0 ? (byte)1 : (byte)0;
            info->Concurrent = settings->Concurrent != 0 ? (byte)1 : (byte)0;
        }

        // Turns the provisional mode on or off at the end of a full blocking GC. Part of do_post_gc.
        [RuntimeExport("RhpGCHeapUpdateProvisionalMode")]
        internal static unsafe void RhpGCHeapUpdateProvisionalMode(ProvisionalModeView* view)
        {
            if (view->Stress != 0)
            {
                if (view->ProvisionalMode != 0)
                {
                    if (unchecked(view->FullCompactingGCCount - view->TriggeredGCCount) >= view->Random)
                    {
                        view->ProvisionalMode = 0;
                        view->OffGCCount = view->FullCompactingGCCount;
                    }
                }
                else if (unchecked(view->FullCompactingGCCount - view->OffGCCount) >= view->Random)
                {
                    view->ProvisionalMode = 1;
                    view->TriggeredGCCount = view->FullCompactingGCCount;
                    view->TriggeredCount++;
                }

                return;
            }

            bool turnOn = view->Settings->EntryMemoryLoad >= view->HighMemoryLoadThreshold &&
                IsProvisionalModeRatioExceeded(view);
            if (view->ProvisionalMode != 0)
            {
                view->ProvisionalMode = turnOn ? 1 : 0;
            }
            else if (turnOn)
            {
                view->ProvisionalMode = 1;
                view->TriggeredCount++;
            }
        }

        // is_pm_ratio_exceeded
        private static unsafe bool IsProvisionalModeRatioExceeded(ProvisionalModeView* view)
        {
            nuint fragmentation = 0;
            nuint size = 0;
            for (int i = 0; i < view->HeapCount; i++)
            {
                byte* generations = view->Generations;
                DynamicData* dynamicData = view->DynamicData;
                if (view->Heaps is not null)
                {
                    generations = view->Heaps[i] + (nint)view->OffsetGenerations;
                    dynamicData = (DynamicData*)(view->Heaps[i] + (nint)view->OffsetDynamicData);
                }

                fragmentation += dynamicData[MaxGeneration].Fragmentation;
                size += GenerationSize(
                    MaxGeneration,
                    generations,
                    view->GenerationSize,
                    ephemeralHeapSegmentLocation: null,
                    alignedMinObjectSize: 0,
                    useRegions: 1,
                    view->OffsetStartRegion,
                    generationAllocationStartOffset: 0);
            }

            double sizeRatio = (double)size / (double)view->TotalHeapSize;
            double fragmentationRatio = (double)fragmentation / (double)size;
            bool highFragmentation = sizeRatio > 0.5 && fragmentationRatio > 0.1;

            // We need to adjust elevation here because if there's enough fragmentation it's not unproductive.
            if (highFragmentation)
            {
                view->Settings->ShouldLockElevation = 0;
            }

            return highFragmentation;
        }
    }
}
