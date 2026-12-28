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
        private const int HeapStateSize = 848;
#endif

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
            internal HeapSegmentPrefix* SavedLohSegmentNoGC;
            internal byte* MinFreeListList; // Server GC only.
            internal nuint FreeListItemsRethreadedInStage2; // Server GC only.
            internal nuint* FreeListSpacePerHeap; // Server GC only.
            internal int CurrentBackgroundGCState;
            internal int ProcessedEphemeralOverflow;
            internal nuint ConcurrentMarkListIndex;
            internal byte* NextSweepObject;
            internal byte* CurrentSweepPosition;
            internal HeapSegmentPrefix* CurrentSweepSegment;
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
            internal byte* MarkStackArray;
            internal int GenerationSkipRatio;
            internal int Gen0MustClearBricks;
            internal HeapSegmentPrefix* FreeableUohSegment;
            internal int BackgroundGCThreadRunning;
            internal byte* BackgroundGCThread;
            internal byte** BackgroundMarkStackTop;
            internal byte** BackgroundMarkStackArray;
            internal nuint BackgroundMarkStackArrayLength;
            internal byte** ConcurrentMarkList;
            internal nuint ConcurrentMarkListLength;
            internal HeapSegmentPrefix* FreeableSohSegment;
            internal nuint LohPinnedQueueLength;
            internal int LohPinnedQueueDecay;
            internal byte* LohPinnedQueue;
            internal int Gen0BricksCleared;
            internal byte* AllocAllocated;
            internal HeapSegmentPrefix* EphemeralHeapSegment;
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
            internal byte* HighestMarked; // Workstation GC only.
            internal byte* LowestMarked; // Workstation GC only.
            internal long AllocationRunningTime; // Workstation GC only.
            internal nuint AllocationRunningAmount; // Workstation GC only.
        }
    }
}
