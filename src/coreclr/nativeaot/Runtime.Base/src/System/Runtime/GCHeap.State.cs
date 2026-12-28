// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace System.Runtime
{
    // The state of the GC that the managed and the native code share.
    internal static partial class RuntimeExports
    {
#if TARGET_64BIT
        // GC_HEAP_STATE_SIZE in gcstate.h
        private const int HeapStateSize = 4688;
        // GC_GLOBAL_STATE_SIZE in gcstate.h
        private const int GlobalStateSize = 1024;
        // HEAP_SEGMENT_SIZE in gcstate.h
        private const int HeapSegmentSize = 184;
        // PINNED_PLUG_SIZE in gcstate.h
        private const int PinnedPlugSize = 144;
#endif

        // Corresponds to gap_reloc_pair, the memory in front of a plug that the plan phase uses.
        [StructLayout(LayoutKind.Sequential)]
        internal struct GapRelocationPair
        {
            internal nuint Gap;
            internal nint Relocation;
            internal short Left;
            internal short Right;
        }

        // Corresponds to mark.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct PinnedPlug
        {
            internal byte* First;
            internal nuint Length;
            internal GapRelocationPair SavedPrePlug;
            internal GapRelocationPair SavedPrePlugRelocation;
            internal GapRelocationPair SavedPostPlug;
            internal GapRelocationPair SavedPostPlugRelocation;
            internal byte* SavedPrePlugInfoRelocationStart;
            internal byte* SavedPostPlugInfoStart;
            internal byte* AllocationContextStartRegion;
            internal int SavedPrePlugInfo;
            internal int SavedPostPlugInfo;
#if DEBUG
            internal GapRelocationPair SavedPostPlugDebug;
#endif
        }

        // A bucket of a free list. Corresponds to alloc_list.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct AllocationList
        {
            internal byte* AddedHead;
            internal byte* AddedTail;
            internal byte* Head;
            internal byte* Tail;
            internal nuint DamageCount;
        }

        // Corresponds to allocator. The first bucket is part of this, and the other ones are at Buckets.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct FreeListAllocator
        {
            internal int FirstBucketBits;
            internal uint BucketCount;
            internal AllocationList FirstBucket;
            internal AllocationList* Buckets;
            internal int GenerationNumber;
        }

        // Corresponds to alloc_context.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct AllocationContext
        {
            internal byte* Pointer;
            internal byte* Limit;
            internal long AllocatedBytes;
            internal long AllocatedBytesUoh;
            internal nint Reserved1;
            internal nint Reserved2;
            internal int AllocationCount;
        }

        // Corresponds to generation. The comments in gcpriv.h say what the fields are for.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct Generation
        {
            internal AllocationContext AllocationContext;
            internal HeapSegment* StartSegment;
            internal HeapSegment* AllocationSegment;
            internal byte* AllocationContextStartRegion;
            internal HeapSegment* TailRegion;
            internal HeapSegment* TailReadOnlyRegion;
            internal FreeListAllocator FreeListAllocator;
            internal nuint FreeListAllocated;
            internal nuint EndSegmentAllocated;
            internal nuint CondemnedAllocated;
            internal nuint SweepAllocated;
            internal int AllocateEndSegment;
            internal nuint FreeListSpace;
            internal nuint FreeObjectSpace;
            internal nuint AllocationSize;
            internal nuint PinnedAllocationCompactSize;
            internal nuint PinnedAllocationSweepSize;
            internal int Number;
            internal int SetBackgroundMarkBit;
            internal byte* LastFreeListAllocated;
        }

        // The tables of a heap. The elements have to be accessed through a pointer to the first one.
        [StructLayout(LayoutKind.Sequential)]
        internal struct GenerationTable
        {
            internal Generation Gen0;
            internal Generation Gen1;
            internal Generation Gen2;
            internal Generation Loh;
            internal Generation Poh;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct DynamicDataTable
        {
            internal DynamicData Gen0;
            internal DynamicData Gen1;
            internal DynamicData Gen2;
            internal DynamicData Loh;
            internal DynamicData Poh;
        }

        // The bucket counts are the ones of the allocators in gcstate.h, without the first bucket.
        [StructLayout(LayoutKind.Sequential, Size = 11 * AllocationListSize)]
        internal struct Gen2AllocationLists
        {
            internal AllocationList First;
        }

        [StructLayout(LayoutKind.Sequential, Size = 6 * AllocationListSize)]
        internal struct LohAllocationLists
        {
            internal AllocationList First;
        }

        [StructLayout(LayoutKind.Sequential, Size = 18 * AllocationListSize)]
        internal struct PohAllocationLists
        {
            internal AllocationList First;
        }

#if TARGET_64BIT
        private const int AllocationListSize = 5 * 8;
#else
        private const int AllocationListSize = 5 * 4;
#endif

        [StructLayout(LayoutKind.Sequential)]
        internal struct RegionFreeLists
        {
            internal RegionFreeList Basic;
            internal RegionFreeList Large;
            internal RegionFreeList Huge;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct SohRegionCounts
        {
            internal int Gen0;
            internal int Gen1;
            internal int Gen2;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct EphemeralRegions
        {
            internal HeapSegment* Gen0;
            internal HeapSegment* Gen1;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct UohSizes
        {
            internal nuint Loh;
            internal nuint Poh;
        }

        // The state of a heap. This is gc_heap_state in gcstate.h, which has to declare the same fields in the same
        // order. Workstation GC only has one, and server GC has one at the start of each gc_heap instance.
        // A bool of the native code is a byte here, and a BOOL is an int.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct HeapState
        {
            internal int GCDoneEventLock;
            internal byte GCDoneEventSet;
            internal int CondemnedGeneration;
            internal int BlockingCollection;
            internal int ElevationRequested;
            internal int GCPolicy;
            internal nuint TotalPromotedBytes;
            internal nuint FinalizationPromotedBytes;
            internal nuint MarkStackTop;
            internal nuint MarkStackBottom;
            internal byte* OldestPinnedPlug;
            internal byte** MarkList;
            internal byte** MarkListEnd;
            internal byte** MarkListIndex;
            internal byte*** MarkListPieceStart;
            internal byte*** MarkListPieceEnd;
            internal byte* MinOverflowAddress;
            internal byte* MaxOverflowAddress;
            internal nuint AllocationContextsUsed;
            internal int SufficientGen0Space;
            internal int DecidePromoteGen1Pins;
            internal byte NoGCOutOfMemory;
            internal HeapSegment* SavedLohSegmentNoGC;
            internal FreeItemList* MinFreeListList; // Server GC only.
            internal nuint FreeListItemsRethreadedInStage2; // Server GC only.
            internal nuint* FreeListSpacePerHeap; // Server GC only.
            internal int CurrentBackgroundGCState;
            internal int ProcessedEphemeralOverflow;
            internal nuint ConcurrentMarkListIndex;
            internal byte* NextSweepObject;
            internal byte* CurrentSweepPosition;
            internal HeapSegment* CurrentSweepSegment;
            internal int BackgroundOverflow;
            internal nuint BackgroundGCMaxgenEndFreeListSize;
            internal int RegionsFreedInSweep;
            internal nuint EndGen0RegionSpace;
            internal nuint EndGen0RegionCommittedSpace;
            internal nuint Gen0PinnedFreeSpace;
            internal byte Gen0LargeChunkFound;
            internal nuint* SurvivedPerRegion;
            internal nuint* OldCardSurvivedPerRegion;
            internal byte SpecialSweep;
            internal uint CardMarkChunkIndexSoh; // Server GC only.
            internal byte CardMarkDoneSoh; // Server GC only.
            internal uint CardMarkChunkIndexLoh; // Server GC only.
            internal uint CardMarkChunkIndexPoh; // Server GC only.
            internal byte CardMarkDoneUoh; // Server GC only.
            internal nuint EphemeralPointersSoh; // Server GC only.
            internal nuint GenerationPointersSoh; // Server GC only.
            internal nuint EphemeralPointersLoh; // Server GC only.
            internal nuint GenerationPointersLoh; // Server GC only.
            internal nuint Gen2RemovedNoUndo;
            internal nuint SavedPinnedPlugIndex;
            internal nuint LohPinnedQueueTop;
            internal nuint LohPinnedQueueBottom;
            internal int LohCompacted;
            internal nuint AllocationQuantum;
            internal ulong LohAllocatedSinceCompactingGC;
            internal int LastGCBeforeOutOfMemory;
            internal int AllocationContextCount; // Server GC only.
            internal byte Gen0AllocatedAfterGC; // Server GC only.
            internal nuint BackgroundSohAllocationCount;
            internal int UohAllocationThreadCount;
            internal nuint MarkStackArrayLength;
            internal PinnedPlug* MarkStackArray;
            internal int GenerationSkipRatio;
            internal int Gen0MustClearBricks;
            internal HeapSegment* FreeableUohSegment;
            internal int BackgroundGCThreadRunning;
            internal byte* BackgroundGCThread;
            internal byte** BackgroundMarkStackTop;
            internal byte** BackgroundMarkStackArray;
            internal nuint BackgroundMarkStackArrayLength;
            internal byte** ConcurrentMarkList;
            internal nuint ConcurrentMarkListLength;
            internal HeapSegment* FreeableSohSegment;
            internal nuint LohPinnedQueueLength;
            internal int LohPinnedQueueDecay;
            internal PinnedPlug* LohPinnedQueue;
            internal int Gen0BricksCleared;
            internal byte* AllocAllocated;
            internal HeapSegment* EphemeralHeapSegment;
            internal byte* FinalizeQueue;
            internal nuint SohAllocationNoGC;
            internal nuint LohAllocationNoGC;
            internal byte* LowestAddress;
            internal byte* HighestAddress;
            internal uint* CardTable;
            internal short* BrickTable;
            internal uint* CardBundleTable;
            internal uint* MarkArray;
            internal byte* VMHeap; // Server GC only.
            internal int HeapNumber; // Server GC only.
            internal byte* BackgroundSavedLowestAddress;
            internal byte* BackgroundSavedHighestAddress;
            internal byte* BackgroundGCAllocationLock;
            internal ulong TimeBackgroundGCLast;
            internal nuint MaxgenPinnedCompactBeforeAdvance;
            internal int GCHistoryIndex;
            internal nuint BackgroundGCOverflowCount;
            internal nuint BackgroundSohSizeEndMark;
            internal int NewGen0RegionsInPlanStart;
            internal int NewRegionsInProcessRemainingRegions;
            internal int NewRegionsInThreading;
            internal int HeapCountHistoryIndex; // Server GC only.
            internal int BackgroundHeapCountHistoryIndex; // Server GC only.
            internal int OutOfMemoryHistoryIndex;
            internal byte** InternalRootArray;
            internal nuint InternalRootArrayIndex;
            internal int HeapAnalyzeSuccess;
            internal ulong TotalAllocationBytesSoh;
            internal ulong TotalAllocationBytesUoh;
            internal nuint PinnedObjectCount;
            internal int VerifyPinnedQueue;
            internal uint FullGCNotificationMaxgenPercent;
            internal nuint FullGCNotificationLastAllocation;
            internal GenerationTable Generations;
            internal DynamicDataTable DynamicData;
            internal Gen2AllocationLists Gen2AllocationLists;
            internal LohAllocationLists LohAllocationLists;
            internal PohAllocationLists PohAllocationLists;
            internal RegionFreeLists FreeRegions;
            internal SohRegionCounts RegionsPerGeneration;
            internal SohRegionCounts PlannedRegionsPerGeneration;
            internal SohRegionCounts SweptInPlanMaxgenRegionsPerGeneration;
            internal EphemeralRegions ReservedFreeRegionsSweptInPlan;
            internal UohSizes BackgroundGCBeginUohSize;
            internal UohSizes EndUohSize;
            internal UohSizes UohAllocatedNoBackgroundGC;
            internal UohSizes UohAllocatedBackgroundGCMarking;
            internal UohSizes UohAllocatedBackgroundGCPlanning;
            internal UohSizes BackgroundGCUohCurrentSize;
            internal byte* HighestMarked; // Workstation GC only.
            internal byte* LowestMarked; // Workstation GC only.
            internal long AllocationRunningTime; // Workstation GC only.
            internal nuint AllocationRunningAmount; // Workstation GC only.
        }

        // The state that all of the heaps share. This is gc_heap::gc_global_state, with the fields in gcstate.h.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct GlobalState
        {
            internal GcMechanisms Settings;
            internal byte** GlobalBridgeList;
            internal nuint GlobalBridgeObjectCount;
            internal byte MarkListOverflow;
            internal int ProceedWithGC;
            internal byte MaxgenSizeIncreased;
            internal int LowMemoryStatus;
            internal byte InternalGCDone;
            internal int GradualDecommitInProgress; // Server GC only.
            internal int* MarkStackBusy; // Server GC only.
            internal int CurrentConcurrentGCState;
            internal int GCBackgroundRunning;
            internal int DoEphemeralGC;
            internal int DoConcurrent;
            internal uint ConcurrentMarkInProgress;
            internal int DontRestartEE;
            internal ulong TotalUohAllocatedLastBackgroundGC;
            internal nuint RegionCount;
            internal byte* EphemeralLow;
            internal byte* EphemeralHigh;
            internal byte* GCLow;
            internal byte* GCHigh;
            internal ulong BeforeDistributeFreeRegionsTime; // Server GC only.
            internal byte* FinalizerWork;
            internal ulong EntryAvailablePhysicalMemory;
            internal int LohCompactionMode;
            internal nuint MarkListSize;
            internal nuint MarkListTotalSize;
            internal byte** MarkList;
            internal byte** MarkListCopy;
            internal byte ProvisionalModeTriggered;
            internal byte ProvisionalModeTriggerFullGC;
            internal ulong GCLastEphemeralDecommitTime;
            internal int KeepBackgroundGCThreads;
            internal byte* BookkeepingCoveredCommitted;
            internal byte* MapRegionToGeneration;
            internal byte* MapRegionToGenerationSkewed;
            internal nuint MarkListPieceSize;
            internal nuint MarkListPieceTotalSize;
            internal byte*** MarkListPiece;
            internal nuint CurrentTotalSohStableSize; // Server GC only.
            internal ulong LastSuspendedEndTime; // Server GC only.
            internal ulong ChangeHeapCountTime; // Server GC only.
            internal nuint GCIndexFullGCEnd; // Server GC only.
            internal byte TriggerInitialGen2; // Server GC only.
            internal byte TriggerBackgroundGCForRethreading; // Server GC only.
            internal int TotalBackgroundGCThreads; // Server GC only.
            internal int LastBackgroundGCHeapCount; // Server GC only.
            internal int LastTotalBackgroundGCThreads; // Server GC only.
            internal nuint CurrentTotalCommitted;
            internal int LatencyLevel;
            internal uint HighMemoryLoadThreshold;
            internal uint MediumHighMemoryLoadThreshold;
            internal uint VeryHighMemoryLoadThreshold;
            internal uint AlmostHighMemoryLoadThreshold;
            internal byte IsRestrictedPhysicalMemory;
            internal ulong MemoryOnePercent;
            internal ulong TotalPhysicalMemory;
            internal int GenerationSkipRatioThreshold;
            internal int ConserveMemorySetting;
            internal byte SpinCountUnitConfig;
            internal nuint SohSegmentSize;
            internal nuint SegmentInfoSize;
            internal byte HardLimitConfig;
            internal nuint HeapHardLimit;
            internal byte UseLargePages;
            internal byte LargePagesEmulationMode;
            internal byte NeverDecommit;
            internal HeapState** Heaps; // Server GC only.
            internal byte GCThreadNoAffinitize; // Server GC only.
            internal nuint MinGen0BalanceDelta; // Server GC only.
            internal nuint MinBalanceThreshold; // Server GC only.
            internal nuint MaxDecommitStepSize; // Server GC only.
            internal byte GCCanUseConcurrent;
            internal byte* BookkeepingStart;
            internal nuint RegionsRange;
            internal byte EnableSpecialRegions;
            internal int LohCompactionAlways;
            internal nuint YoungestGenerationDesiredThreshold;
            internal int DynamicAdaptationMode; // Server GC only.
            internal int GCHistoryIndex;
            internal byte ProvisionalModeStressOn;
            internal nuint ProvisionalTriggeredGCCount;
            internal nuint ProvisionalOffGCCount;
            internal nuint ProvisionalTriggeredCount;
            internal nuint CurrentTotalCommittedBookkeeping;
            internal ulong SuspendedStartTime;
            internal ulong EndGCTime;
            internal ulong TotalSuspendedTime;
            internal ulong ProcessStartTime;
            internal ulong LastAllocationResetSuspendedEndTime;
            internal nuint MaxPeakHeapSize;
            internal nuint LastLevelCacheSize;
            internal int LastBackgroundGCInfoIndex;
            internal byte IsLastRecordedBackgroundGC;
            internal int SavedBackgroundGCTuningReason;
            internal nuint HeapCountChangeCancelledCountPrepare; // Server GC only.
            internal ulong TotalChangeHeapCount; // Server GC only.
            internal ulong TotalChangeHeapCountTime; // Server GC only.
            internal int BackgroundGCThreadCreationHistoryIndex; // Server GC only.
            internal nuint BackgroundGCThreadCountCreated; // Server GC only.
            internal nuint BackgroundGCThreadCountCreatedThreadExisted; // Server GC only.
            internal nuint BackgroundGCThreadCountCreationFailed; // Server GC only.
            internal nuint BackgroundGCInitialGCIndex; // Server GC only.
            internal short BackgroundGCInitialHeapCount; // Server GC only.
            internal nuint HeapCountChangeCancelledCountBackgroundGC; // Server GC only.
            internal byte InformationalEventEnabled;
            internal ulong* GCTimeInfo;
            internal ulong* BackgroundGCTimeInfo;
            internal byte* LohCompactInfo;
            internal nuint PhysicalMemoryFromConfig;
            internal nuint Gen0MinBudgetFromConfig;
            internal nuint Gen0MaxBudgetFromConfig;
            internal int HighMemoryPercentFromConfig;
            internal byte UseFrozenSegments;
            internal int ResetMemory;
            internal uint FullGCNotificationLohPercent;
            internal byte FullGCApproachEventSet;
            internal int FullGCNotificationLastGCWasConcurrent;
            internal byte TempDisableConcurrent;
            internal int GCStarted;
            internal nuint MinSegmentSizeShift;
            internal nuint ReservedMemory;
            internal nuint ReservedMemoryLimit;
            internal int HeapCount; // Server GC only.
            internal int MaxHeapCount; // Server GC only.
            internal byte* SegmentTable;
            internal GcMechanisms SavedBackgroundGCSettings;
        }
    }
}
