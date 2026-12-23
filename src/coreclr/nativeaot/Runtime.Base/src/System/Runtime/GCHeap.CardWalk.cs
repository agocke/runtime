// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Walks the objects covered by set cards in older generations. This is the managed counterpart of
    // mark_through_cards_for_segments, mark_through_cards_for_uoh_objects and card_marking_enumerator
    // for regions; the constants are checked against the native definitions in relocate_compact.cpp.
    internal static partial class RuntimeExports
    {
        private const nuint WalkCardSize = 256;
        private const nuint WalkBrickSize = 4096;
        private const nuint WalkCardWordWidth = 32;
        private const nuint WalkBundleSize = 32;
        private const nuint WalkChunkSize = WalkCardSize * WalkCardWordWidth * WalkBundleSize * 8;
        private const uint InvalidChunkIndex = uint.MaxValue;
        private const nuint HeapSegmentFlagsSwept = 16;

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct CardWalkView
        {
            internal RelocateSurvivorsView* Relocation;

            // Null when relocating, otherwise the references into condemned generations are marked.
            internal MarkPhaseView* Mark;
            internal HeapSegmentPrefix* FirstSegment;
            internal HeapSegmentPrefix* YoungerSegment;
            internal int* ChunkIndexCounter;
            internal byte* EphemeralLow;
            internal byte* EphemeralHigh;
            internal uint* MarkArray;
            internal byte* BackgroundSavedLowestAddress;
            internal byte* BackgroundSavedHighestAddress;
            internal byte* CurrentSweepPosition;
            internal nuint OffsetBackgroundAllocated;
            internal int Generation;
            internal int RegionPlanGenerationShift;
            internal uint IsUoh;
            internal uint BackgroundPlanning;
            internal uint CardBundlesEnabled;

            // Outputs, used to compute the efficiency of the card table.
            internal nuint CrossGenerationReferences;
            internal nuint CondemnedReferences;
        }

        private unsafe struct CardWalkState
        {
            internal HeapSegmentPrefix* Segment;
            internal byte* End;
            internal byte* StartAddress;
            internal byte* Limit;
            internal nuint Card;
            internal nuint EndCard;
            internal nuint CardWordEnd;
            internal nuint CrossGenerationPointers;
            internal bool Found;
            internal bool ConsiderBackgroundMark;
            internal bool CheckCurrentSweep;

            // Chunk enumerator, used when GC threads share the cards of a heap.
            internal HeapSegmentPrefix* ChunkSegment;
            internal byte* ChunkHigh;
            internal uint SegmentStartChunkIndex;
            internal uint OldChunkIndex;
        }

        [RuntimeExport("RhpGCHeapWalkThroughCards")]
        internal static unsafe void RhpGCHeapWalkThroughCards(CardWalkView* view)
        {
            uint* cardTable = view->Relocation->CardTable;
            bool sharesChunks = view->ChunkIndexCounter is not null;
            bool isUoh = view->IsUoh != 0;
            int generation = view->Generation;

            CardWalkState state = default;
            state.ChunkSegment = view->FirstSegment;
            state.OldChunkIndex = InvalidChunkIndex;
            EnterCardWalkSegment(view, &state, view->FirstSegment);
            byte* begin = state.Segment->Mem;
            byte* lastObject = begin;

            while (true)
            {
                if ((!isUoh || lastObject < state.End) && CardOf(lastObject) > state.Card)
                {
                    if (state.CrossGenerationPointers == 0)
                    {
                        byte* lastObjectProcessed = sharesChunks && state.Limit < lastObject ? state.Limit : lastObject;
                        ClearCards(cardTable, state.Card, CardOf(lastObjectProcessed));
                    }

                    state.CrossGenerationPointers = 0;
                    state.Card = CardOf(lastObject);
                }

                if ((!isUoh || lastObject < state.End) && state.Card >= state.EndCard)
                {
                    if (sharesChunks)
                    {
                        // Find another chunk with some cards set.
                        state.Found = FindNextCardChunk(view, &state);
                    }
                    else
                    {
                        state.Found = FindCard(view, &state.Card, state.CardWordEnd, &state.EndCard);
                        if (state.Found)
                        {
                            byte* cardAddress = CardAddress(state.Card);
                            state.StartAddress = cardAddress > begin ? cardAddress : begin;
                        }

                        state.Limit = Min(state.End, CardAddress(state.EndCard));
                    }
                }

                if (!state.Found || lastObject >= state.End || CardAddress(state.Card) >= state.End)
                {
                    if (state.Found && state.CrossGenerationPointers == 0)
                    {
                        ClearCards(cardTable, state.Card, isUoh ? state.Card + 1 : state.EndCard);
                    }

                    state.CrossGenerationPointers = 0;
                    HeapSegmentPrefix* segment = state.Segment;
                    if (sharesChunks)
                    {
                        // Keep incrementing the shared index until this segment has no more chunks.
                        while (MoveToNextCardChunk(view, &state, out _, out _))
                        {
                        }
                    }

                    segment = isUoh ? HeapSegmentNextReadWrite(segment) : HeapSegmentNextInRange(segment);
                    if (segment is null && !isUoh)
                    {
                        generation--;
                        if (generation > view->Relocation->CondemnedGeneration)
                        {
                            segment = view->YoungerSegment;
                            Debug.Assert(state.ChunkSegment is null || !sharesChunks);
                            state.ChunkSegment = segment;
                        }
                    }

                    if (segment is null)
                    {
                        break;
                    }

                    EnterCardWalkSegment(view, &state, segment);
                    begin = segment->Mem;
                    lastObject = begin;
                    continue;
                }

                Debug.Assert(CompactionCardIsSet(cardTable, state.Card));
                byte* objectAddress = isUoh ? lastObject : FindFirstObject(view->Relocation, state.StartAddress, lastObject);
                Debug.Assert(objectAddress >= lastObject);
                lastObject = WalkCardRun(view, &state, objectAddress, generation, isUoh);
            }
        }

        // Visits the objects of the current run of set cards and returns the object to continue with.
        private static unsafe byte* WalkCardRun(
            CardWalkView* view,
            CardWalkState* state,
            byte* objectAddress,
            int generation,
            bool isUoh)
        {
            RelocateSurvivorsView* relocation = view->Relocation;
            while (objectAddress < state->Limit)
            {
                nuint objectSize = GetObjectSize(objectAddress);
                Debug.Assert(objectSize != 0);
                byte* nextObject = objectAddress + (nint)AlignCompactedObjectSize(objectSize);
                byte* continueObject = nextObject;

                if (nextObject >= state->StartAddress &&
                    ShouldConsiderObject(view, state, objectAddress) &&
                    ContainsGCPointers(objectAddress))
                {
                    GCDescSlotEnumerator slots = default;
                    slots.Initialize(
                        GetMethodTable(objectAddress),
                        objectAddress,
                        objectSize,
                        state->StartAddress,
                        useStartAddress: true,
                        objectAddress + (nint)objectSize - sizeof(nuint));

                    while (slots.MoveNext())
                    {
                        byte** slot = slots.Current;
                        if (CardOf((byte*)slot) > state->Card && TransitionCard(view, state, (byte*)slot))
                        {
                            // The slot is past the end of the run.
                            if (state->Found && CardAddress(state->Card) < nextObject)
                            {
                                // The next run also covers this object: skip to it.
                                if (!slots.AdvanceTo(state->StartAddress))
                                {
                                    continue;
                                }

                                slot = slots.Current;
                            }
                            else if (isUoh)
                            {
                                break;
                            }
                            else if (state->Found && state->StartAddress < state->Limit)
                            {
                                continueObject = FindFirstObject(relocation, state->StartAddress, objectAddress);
                                break;
                            }
                            else
                            {
                                return objectAddress;
                            }
                        }

                        if (view->Mark is not null)
                        {
                            MarkThroughCardSlot(view, state, *slot, generation);
                        }
                        else
                        {
                            RelocateCardReference(view, state, slot, generation);
                        }
                    }
                }

                if (!isUoh)
                {
                    FixBrickToHighest(relocation->BrickTable, relocation->LowestAddress, WalkBrickSize, objectAddress, nextObject);
                }

                objectAddress = continueObject;
            }

            return objectAddress;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void MarkThroughCardSlot(
            CardWalkView* view,
            CardWalkState* state,
            byte* child,
            int generation)
        {
            if (child < view->EphemeralLow || child >= view->EphemeralHigh)
            {
                return;
            }

            MarkPhaseView* mark = view->Mark;
            int childGeneration = GetRegionGeneration(mark, child);
            if (childGeneration <= mark->CondemnedGeneration)
            {
                view->CondemnedReferences++;

                // Cards are only walked when max_generation is not condemned, so the mark list is in use.
                MarkCardReference(mark, &mark->Heaps[mark->CurrentHeapNumber], child, updateMarkList: true);
            }

            if (childGeneration < generation)
            {
                view->CrossGenerationReferences++;
                state->CrossGenerationPointers++;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void RelocateCardReference(
            CardWalkView* view,
            CardWalkState* state,
            byte** slot,
            int generation)
        {
            byte* child = *slot;
            if (child < view->EphemeralLow || child >= view->EphemeralHigh)
            {
                return;
            }

            RelocateSurvivorsView* relocation = view->Relocation;
            int childGeneration = relocation->RegionGenerationMap[(nuint)child >> relocation->SegmentShift] &
                relocation->RegionGenerationMask;
            if (childGeneration <= relocation->CondemnedGeneration)
            {
                child = RelocateSurvivorAddress(relocation, child);
                *slot = child;
            }

            int planGeneration = relocation->RegionGenerationMap[(nuint)child >> relocation->SegmentShift] >>
                view->RegionPlanGenerationShift;
            if (planGeneration < generation)
            {
                state->CrossGenerationPointers++;
            }
        }

        // Moves to the card covering address. Returns true when that is past the current run, in which
        // case the next run has been looked up.
        private static unsafe bool TransitionCard(CardWalkView* view, CardWalkState* state, byte* address)
        {
            bool sharesChunks = view->ChunkIndexCounter is not null;
            state->Found = false;
            if (state->CrossGenerationPointers == 0)
            {
                byte* clearingLimit = sharesChunks && state->Limit < address ? state->Limit : address;
                ClearCards(view->Relocation->CardTable, state->Card, CardOf(clearingLimit));
            }

            state->CrossGenerationPointers = 0;
            state->Card = CardOf(address);
            if (state->Card < state->EndCard)
            {
                return false;
            }

            state->Found = FindCard(view, &state->Card, state->CardWordEnd, &state->EndCard);
            if (state->Found)
            {
                state->StartAddress = CardAddress(state->Card);
            }

            state->Limit = Min(state->End, CardAddress(state->EndCard));
            if (sharesChunks && !state->Found)
            {
                state->CardWordEnd = 0;
                state->Found = FindNextCardChunk(view, state);
            }

            return true;
        }

        private static unsafe void EnterCardWalkSegment(CardWalkView* view, CardWalkState* state, HeapSegmentPrefix* segment)
        {
            state->Segment = segment;
            state->End = segment->Allocated;
            state->Card = CardOf(segment->Mem);
            state->EndCard = 0;
            state->CardWordEnd = view->ChunkIndexCounter is not null ? 0 : CardWordEndOf(segment->Allocated);

            state->ConsiderBackgroundMark = false;
            state->CheckCurrentSweep = false;
            if (view->BackgroundPlanning != 0 &&
                (segment->Flags & HeapSegmentFlagsSwept) == 0 &&
                view->CurrentSweepPosition != segment->Reserved &&
                SegmentField(segment, view->OffsetBackgroundAllocated) is not null)
            {
                state->ConsiderBackgroundMark = true;
                state->CheckCurrentSweep = InRangeForSegment(view->CurrentSweepPosition, segment);
            }
        }

        // Objects that a background GC found dead but has not swept yet must not be looked at.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe bool ShouldConsiderObject(CardWalkView* view, CardWalkState* state, byte* objectAddress)
        {
            if (!state->ConsiderBackgroundMark ||
                (state->CheckCurrentSweep && objectAddress < view->CurrentSweepPosition) ||
                objectAddress >= SegmentField(state->Segment, view->OffsetBackgroundAllocated) ||
                objectAddress < view->BackgroundSavedLowestAddress ||
                objectAddress >= view->BackgroundSavedHighestAddress)
            {
                return true;
            }

            nuint bitIndex = (nuint)objectAddress / (2 * (nuint)sizeof(nuint));
            return (view->MarkArray[bitIndex / 32] & (1u << (int)(bitIndex % 32))) != 0;
        }

        private static unsafe bool FindNextCardChunk(CardWalkView* view, CardWalkState* state)
        {
            while (true)
            {
                if (state->CardWordEnd != 0 && FindCard(view, &state->Card, state->CardWordEnd, &state->EndCard))
                {
                    state->StartAddress = CardAddress(state->Card);
                    state->Limit = Min(state->ChunkHigh, CardAddress(state->EndCard));
                    return true;
                }

                // This chunk is exhausted, get the next one.
                if (!MoveToNextCardChunk(view, state, out byte* chunkLow, out byte* chunkHigh))
                {
                    return false;
                }

                nuint firstCard = CardOf(chunkLow);
                if (firstCard > state->Card)
                {
                    state->Card = firstCard;
                }

                state->CardWordEnd = CardWordEndOf(chunkHigh);
            }
        }

        // Claims the next chunk of the current segment. Chunk indexes are shared by all GC threads and run
        // across the segments of a generation, so an index that belongs to a later segment is kept.
        private static unsafe bool MoveToNextCardChunk(CardWalkView* view, CardWalkState* state, out byte* low, out byte* high)
        {
            low = null;
            high = null;
            if (state->ChunkSegment is null)
            {
                return false;
            }

            uint chunkIndex = state->OldChunkIndex;
            state->OldChunkIndex = InvalidChunkIndex;
            if (chunkIndex == InvalidChunkIndex)
            {
                chunkIndex = (uint)Interlocked.Increment(ref *view->ChunkIndexCounter);
            }

            while (true)
            {
                HeapSegmentPrefix* segment = state->ChunkSegment;
                uint chunkIndexInSegment = unchecked(chunkIndex - state->SegmentStartChunkIndex);
                byte* start = segment->Mem;
                byte* end = segment->Allocated;
                byte* alignedStart = (byte*)((nuint)start & ~(WalkChunkSize - 1));
                uint chunkCount = (uint)(((nuint)(end - alignedStart) + WalkChunkSize - 1) / WalkChunkSize);
                if (chunkIndexInSegment < chunkCount)
                {
                    if (segment != state->Segment)
                    {
                        state->OldChunkIndex = chunkIndex;
                        return false;
                    }

                    low = chunkIndexInSegment == 0
                        ? start
                        : alignedStart + (nint)(chunkIndexInSegment * WalkChunkSize);
                    high = chunkIndexInSegment + 1 == chunkCount
                        ? end
                        : alignedStart + (nint)((chunkIndexInSegment + 1) * WalkChunkSize);
                    state->ChunkHigh = high;
                    return true;
                }

                state->ChunkSegment = HeapSegmentNextInRange(segment);
                state->SegmentStartChunkIndex += chunkCount;
                if (state->ChunkSegment is null)
                {
                    state->OldChunkIndex = chunkIndex;
                    return false;
                }
            }
        }

        // Finds the first run of set cards at or after *card that starts before cardWordEnd.
        private static unsafe bool FindCard(CardWalkView* view, nuint* card, nuint cardWordEnd, nuint* endCard)
        {
            uint* cardTable = view->Relocation->CardTable;
            nuint cardWord = *card / WalkCardWordWidth;
            if (cardWord >= cardWordEnd)
            {
                return false;
            }

            // Consult the card bundles before fetching a new card word.
            uint bitPosition = (uint)(*card % WalkCardWordWidth);
            uint cardWordValue = bitPosition == 0 ? 0 : cardTable[cardWord] >> (int)bitPosition;
            if (cardWordValue == 0)
            {
                if (bitPosition != 0)
                {
                    cardWord++;
                }

                if (!FindCardWord(view, &cardWord, cardWordEnd))
                {
                    return false;
                }

                cardWordValue = cardTable[cardWord];
                bitPosition = 0;
            }

            while ((cardWordValue & 1) == 0)
            {
                cardWordValue >>= 1;
                bitPosition++;
            }

            *card = cardWord * WalkCardWordWidth + bitPosition;
            do
            {
                // Keep going until we get to a card that is not set.
                bitPosition++;
                cardWordValue >>= 1;
                if (bitPosition == WalkCardWordWidth && cardWord < cardWordEnd - 1)
                {
                    do
                    {
                        cardWordValue = cardTable[++cardWord];
                    }
                    while (cardWord < cardWordEnd - 1 && cardWordValue == uint.MaxValue);

                    bitPosition = 0;
                }
            }
            while ((cardWordValue & 1) != 0);

            *endCard = cardWord * WalkCardWordWidth + bitPosition;
            return true;
        }

        // Finds the first nonzero card word at or after *cardWord, clearing the bundles found to be empty.
        private static unsafe bool FindCardWord(CardWalkView* view, nuint* cardWord, nuint cardWordEnd)
        {
            uint* cardTable = view->Relocation->CardTable;
            nuint word = *cardWord;
            if (view->CardBundlesEnabled == 0)
            {
                for (; word < cardWordEnd; word++)
                {
                    if (cardTable[word] != 0)
                    {
                        *cardWord = word;
                        return true;
                    }
                }

                return false;
            }

            uint* bundleTable = view->Relocation->CardBundleTable;
            nuint bundle = word / WalkBundleSize;
            nuint endBundle = (cardWordEnd + WalkBundleSize - 1) / WalkBundleSize;
            while (true)
            {
                // Find a nonzero bundle.
                while (bundle < endBundle)
                {
                    uint bundleBits = bundleTable[bundle / 32] >> (int)(bundle % 32);
                    if (bundleBits != 0)
                    {
                        while ((bundleBits & 1) == 0)
                        {
                            bundleBits >>= 1;
                            bundle++;
                        }

                        break;
                    }

                    bundle += 32 - bundle % 32;
                }

                if (bundle >= endBundle)
                {
                    return false;
                }

                nuint bundleStart = bundle * WalkBundleSize;
                nuint bundleEnd = bundleStart + WalkBundleSize;
                nuint current = bundleStart > word ? bundleStart : word;
                nuint currentEnd = bundleEnd < cardWordEnd ? bundleEnd : cardWordEnd;
                while (current < currentEnd && cardTable[current] == 0)
                {
                    current++;
                }

                if (current != currentEnd)
                {
                    *cardWord = current;
                    return true;
                }

                // Explore the beginning and the end of the bundle so that it can possibly be cleared.
                if (word == bundleStart + 1 && cardTable[word - 1] == 0)
                {
                    word--;
                }

                while (current < bundleEnd && cardTable[current] == 0)
                {
                    current++;
                }

                if (word <= bundleStart && current == bundleEnd)
                {
                    ClearBundleBit(&bundleTable[bundle / 32], 1u << (int)(bundle % 32), view->Relocation->InterlockedCardBundles != 0);
                }

                bundle++;
            }
        }

        private static unsafe void ClearBundleBit(uint* bundleWord, uint bit, bool interlocked)
        {
            if (!interlocked)
            {
                *bundleWord &= ~bit;
                return;
            }

            uint currentValue = *bundleWord;
            while ((currentValue & bit) != 0)
            {
                uint previousValue = (uint)Interlocked.CompareExchange(
                    ref *(int*)bundleWord,
                    (int)(currentValue & ~bit),
                    (int)currentValue);
                if (previousValue == currentValue)
                {
                    break;
                }

                currentValue = previousValue;
            }
        }

        // Finds the object that contains start, searching from firstObject, and fixes the bricks on the way.
        private static unsafe byte* FindFirstObject(RelocateSurvivorsView* view, byte* start, byte* firstObject)
        {
            short* brickTable = view->BrickTable;
            byte* lowestAddress = view->LowestAddress;
            nuint brick = WalkBrickOf(lowestAddress, start);
            byte* objectAddress = firstObject;
            if (brick != WalkBrickOf(lowestAddress, firstObject) && start > firstObject)
            {
                nint minBrick = (nint)WalkBrickOf(lowestAddress, firstObject);
                nint previousBrick = (nint)brick - 1;
                while (previousBrick >= minBrick)
                {
                    int brickEntry = brickTable[previousBrick];
                    Debug.Assert(brickEntry != 0);
                    if (brickEntry >= 0)
                    {
                        objectAddress = lowestAddress + previousBrick * (nint)WalkBrickSize + brickEntry - 1;
                        break;
                    }

                    previousBrick += brickEntry;
                }

                Debug.Assert(objectAddress <= start);
            }

            byte* nextObject = objectAddress + (nint)AlignCompactedObjectSize(GetObjectSize(objectAddress));
            nuint currentBrick = (nuint)nextObject / WalkBrickSize;
            nuint firstBrick = (nuint)firstObject / WalkBrickSize;
            while (nextObject <= start)
            {
                byte* nextBoundary = Min((byte*)(((nuint)nextObject & ~(WalkBrickSize - 1)) + WalkBrickSize), start + 1);
                do
                {
                    objectAddress = nextObject;
                    nextObject = objectAddress + (nint)AlignCompactedObjectSize(GetObjectSize(objectAddress));
                }
                while (nextObject < nextBoundary);

                nuint nextBrick = (nuint)nextObject / WalkBrickSize;
                if (nextBrick != currentBrick)
                {
                    if (currentBrick >= firstBrick)
                    {
                        SetBricksForObject(view, objectAddress, WalkBrickOf(lowestAddress, nextObject));
                    }

                    currentBrick = nextBrick;
                }
            }

            if (WalkBrickOf(lowestAddress, objectAddress) < brick)
            {
                SetBricksForObject(view, objectAddress, brick);
            }

            return objectAddress;
        }

        // Points the brick of the object at it, and the following bricks before endBrick back at that brick.
        private static unsafe void SetBricksForObject(RelocateSurvivorsView* view, byte* objectAddress, nuint endBrick)
        {
            nuint objectBrick = WalkBrickOf(view->LowestAddress, objectAddress);
            SetBrick(view->BrickTable, objectBrick,
                (nint)(objectAddress - (view->LowestAddress + (nint)(objectBrick * WalkBrickSize))));
            for (nuint brick = objectBrick + 1; brick < endBrick; brick++)
            {
                SetBrick(view->BrickTable, brick, (nint)objectBrick - (nint)brick);
            }
        }

        private static unsafe nuint WalkBrickOf(byte* lowestAddress, byte* address) =>
            (nuint)(address - lowestAddress) / WalkBrickSize;

        private static unsafe nuint CardOf(byte* address) => (nuint)address / WalkCardSize;

        private static unsafe byte* CardAddress(nuint card) => (byte*)(card * WalkCardSize);

        private static unsafe nuint CardWordEndOf(byte* address) =>
            ((nuint)address + WalkCardSize * WalkCardWordWidth - 1) / (WalkCardSize * WalkCardWordWidth);

        private static unsafe byte* Min(byte* left, byte* right) => left < right ? left : right;
    }
}
