// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

using Internal.Runtime;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct CardRelocationScanResult
        {
            internal byte* NextObject;
            internal nuint Card;
            internal nuint PendingCrossGenerationReferences;
            internal nuint CrossGenerationReferences;
            internal nuint CondemnedReferences;
            internal nuint ClearedCards;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct RelocateSurvivorsView
        {
            internal byte** LastPlug;
            internal int* IsShortened;
            internal byte** PinnedPlugEntry;
            internal byte* MarkStackArray;
            internal nuint* MarkStackBottom;
            internal nuint MarkStackTop;
            internal byte** OldestPinnedPlug;
            internal byte* LowestAddress;
            internal byte* HighestAddress;
            internal byte* GcLow;
            internal byte* GcHigh;
            internal byte* RegionGenerationMap;
            internal short* BrickTable;
            internal uint* CardTable;
            internal nuint MarkSize;
            internal nuint OffsetMarkFirst;
            internal nuint OffsetSavedPrePlugInfo;
            internal nuint OffsetSavedPostPlugInfo;
            internal nuint OffsetSavedPrePlugRelocation;
            internal nuint OffsetSavedPostPlugRelocation;
            internal nuint OffsetSavedPrePlugRelocationStart;
            internal nuint OffsetSavedPostPlugInfoStart;
            internal nuint ObjectAlignment;
            internal nuint PlugAndGapSize;
            internal nuint GapRelocationPairSize;
            internal nuint MinimumPrePinObjectSize;
            internal nuint CardSize;
            internal nuint BrickSize;
            internal int SegmentShift;
            internal int CondemnedGeneration;
            internal int RegionGenerationMask;
            internal int RegionSipMask;
            internal int RegionDemotedMask;
            internal uint* CardBundleTable;
            internal nuint CardBundleSize;
        }

        [RuntimeExport("RhpGCHeapRelocateSurvivorsInBrick")]
        internal static unsafe void RhpGCHeapRelocateSurvivorsInBrick(
            RelocateSurvivorsView* view,
            byte* tree,
            byte* finalPlugEnd)
        {
            Debug.Assert(view is not null);
            Debug.Assert(view->LastPlug is not null);
            Debug.Assert(view->IsShortened is not null);
            Debug.Assert(view->PinnedPlugEntry is not null);
            Debug.Assert(view->MarkStackBottom is not null);
            Debug.Assert(view->OldestPinnedPlug is not null);
            Debug.Assert(view->MarkStackArray is not null);
            Debug.Assert(view->MarkSize != 0);
            Debug.Assert(view->ObjectAlignment != 0);
            Debug.Assert(view->CardSize != 0);
            Debug.Assert(view->BrickSize != 0);

            if (tree is null)
            {
                byte* lastPlug = *view->LastPlug;
                if (lastPlug is not null)
                {
                    Debug.Assert(finalPlugEnd is not null);
                    RelocateSurvivorsInPlug(view, lastPlug, finalPlugEnd, *view->IsShortened != 0);
                    *view->LastPlug = null;
                }

                return;
            }

            RelocateSurvivorsInBrick(view, tree);
        }

        [RuntimeExport("RhpGCHeapRelocateThroughCardsRange")]
        internal static unsafe void RhpGCHeapRelocateThroughCardsRange(
            byte* firstObject,
            byte* startAddress,
            byte* limit,
            int currentGeneration,
            byte* gcLow,
            byte* gcHigh,
            byte* ephemeralLow,
            byte* ephemeralHigh,
            byte* regionGenerationMap,
            int segmentShift,
            int condemnedGeneration,
            int regionGenerationMask,
            int regionSipMask,
            int regionPlanGenerationShift,
            nuint objectAlignment,
            nuint cardSize,
            nuint brickSize,
            byte* lowestAddress,
            short* brickTable,
            uint* cardTable,
            nuint firstCard,
            nuint pendingCrossGenerationReferences,
            CardRelocationScanResult* result)
        {
            Debug.Assert(firstObject is not null);
            Debug.Assert(startAddress is not null);
            Debug.Assert(limit is not null);
            Debug.Assert(regionGenerationMap is not null);
            Debug.Assert(brickTable is not null);
            Debug.Assert(cardTable is not null);
            Debug.Assert(result is not null);
            Debug.Assert(objectAlignment != 0 && (objectAlignment & (objectAlignment - 1)) == 0);
            Debug.Assert(cardSize != 0);
            Debug.Assert(brickSize != 0);

            result->Card = firstCard;
            result->PendingCrossGenerationReferences = pendingCrossGenerationReferences;
            result->CrossGenerationReferences = 0;
            result->CondemnedReferences = 0;
            result->ClearedCards = 0;

            byte* objectAddress = firstObject;
            while (objectAddress < limit)
            {
                nuint objectSize = GetObjectSize(objectAddress);
                Debug.Assert(objectSize != 0);
                byte* nextObject = (byte*)((nuint)objectAddress +
                    ((objectSize + objectAlignment - 1) & ~(objectAlignment - 1)));
                if (nextObject > limit)
                {
                    break;
                }

                if (nextObject >= startAddress && ContainsGCPointers(objectAddress))
                {
                    MethodTable* methodTable = GetMethodTable(objectAddress);
                    GCDescSlotEnumerator slots = default;
                    slots.Initialize(
                        methodTable,
                        objectAddress,
                        objectSize,
                        startAddress,
                        useStartAddress: true,
                        (byte*)((nuint)objectAddress + objectSize - (nuint)sizeof(nuint)));

                    while (slots.MoveNext())
                    {
                        byte** slot = slots.Current;
                        nuint card = (nuint)slot / cardSize;
                        if (card > result->Card)
                        {
                            if (result->PendingCrossGenerationReferences == 0)
                            {
                                ClearCards(cardTable, result->Card, card);
                                result->ClearedCards += card - result->Card;
                            }

                            result->CrossGenerationReferences += result->PendingCrossGenerationReferences;
                            result->PendingCrossGenerationReferences = 0;
                            result->Card = card;
                        }

                        byte* referencedObject = *slot;
                        if (referencedObject is null ||
                            referencedObject < ephemeralLow ||
                            referencedObject >= ephemeralHigh)
                        {
                            continue;
                        }

                        nuint regionIndex = (nuint)referencedObject >> segmentShift;
                        byte regionInfo = regionGenerationMap[regionIndex];
                        if ((regionInfo & regionGenerationMask) <= condemnedGeneration)
                        {
                            result->CondemnedReferences++;
                            if (referencedObject >= gcLow &&
                                referencedObject < gcHigh &&
                                (regionInfo & (regionGenerationMask | regionSipMask)) <= condemnedGeneration)
                            {
                                referencedObject = RelocateAddress(referencedObject, lowestAddress, brickTable, brickSize);
                                *slot = referencedObject;
                            }
                        }

                        regionIndex = (nuint)referencedObject >> segmentShift;
                        int planGeneration = regionGenerationMap[regionIndex] >> regionPlanGenerationShift;
                        if (planGeneration < currentGeneration)
                        {
                            result->PendingCrossGenerationReferences++;
                        }
                    }
                }

                FixBrickToHighest(brickTable, lowestAddress, brickSize, objectAddress, nextObject);
                objectAddress = nextObject;
            }

            result->NextObject = objectAddress;
        }

        private static unsafe void RelocateSurvivorsInBrick(RelocateSurvivorsView* view, byte* tree)
        {
            short leftChild = *(short*)(tree - (nint)(2 * sizeof(nuint)));
            if (leftChild != 0)
            {
                RelocateSurvivorsInBrick(view, tree + leftChild);
            }

            bool hasPrePlugInfo = false;
            bool hasPostPlugInfo = false;
            if (tree == *view->OldestPinnedPlug)
            {
                nuint markIndex = *view->MarkStackBottom;
                Debug.Assert(markIndex < view->MarkStackTop);
                byte* markEntry = view->MarkStackArray + (nint)(markIndex * view->MarkSize);
                Debug.Assert(*(byte**)(markEntry + (nint)view->OffsetMarkFirst) == tree);
                hasPrePlugInfo = *(int*)(markEntry + (nint)view->OffsetSavedPrePlugInfo) != 0;
                hasPostPlugInfo = *(int*)(markEntry + (nint)view->OffsetSavedPostPlugInfo) != 0;
                *view->PinnedPlugEntry = markEntry;
                *view->MarkStackBottom = markIndex + 1;
                *view->OldestPinnedPlug = markIndex + 1 < view->MarkStackTop
                    ? *(byte**)(view->MarkStackArray + (nint)((markIndex + 1) * view->MarkSize + view->OffsetMarkFirst))
                    : null;
            }

            byte* lastPlug = *view->LastPlug;
            if (lastPlug is not null)
            {
                nuint gapSize = NodeGapSize(tree);
                byte* lastPlugEnd = tree - (nint)gapSize;
                bool checkLastObject = *view->IsShortened != 0 || hasPrePlugInfo;
                RelocateSurvivorsInPlug(view, lastPlug, lastPlugEnd, checkLastObject);
            }
            else
            {
                Debug.Assert(!hasPrePlugInfo);
            }

            *view->LastPlug = tree;
            *view->IsShortened = hasPostPlugInfo ? 1 : 0;

            short rightChild = *(short*)(tree - (nint)(2 * sizeof(nuint)) + sizeof(short));
            if (rightChild != 0)
            {
                RelocateSurvivorsInBrick(view, tree + rightChild);
            }
        }

        private static unsafe void RelocateSurvivorsInPlug(
            RelocateSurvivorsView* view,
            byte* plug,
            byte* plugEnd,
            bool checkLastObject)
        {
            if (checkLastObject)
            {
                RelocateShortenedSurvivors(view, plug, plugEnd);
                return;
            }

            byte* objectAddress = plug;
            while (objectAddress < plugEnd)
            {
                nuint objectSize = GetObjectSize(objectAddress);
                byte* nextObject = (byte*)((nuint)objectAddress +
                    ((objectSize + view->ObjectAlignment - 1) & ~(view->ObjectAlignment - 1)));
                RelocateObject(view, objectAddress, objectSize);
                Debug.Assert(objectSize != 0);
                objectAddress = nextObject;
            }
        }

        private static unsafe void RelocateShortenedSurvivors(
            RelocateSurvivorsView* view,
            byte* plug,
            byte* plugEnd)
        {
            byte* pinnedPlugEntry = *view->PinnedPlugEntry;
            Debug.Assert(pinnedPlugEntry is not null);
            byte* pinnedPlug = *(byte**)(pinnedPlugEntry + (nint)view->OffsetMarkFirst);
            int prePlugInfo = *(int*)(pinnedPlugEntry + (nint)view->OffsetSavedPrePlugInfo);
            int postPlugInfo = *(int*)(pinnedPlugEntry + (nint)view->OffsetSavedPostPlugInfo);
            bool isPinned = plug == pinnedPlug;
            bool checkShortObject = isPinned
                ? (postPlugInfo & (1 << (sizeof(int) * 8 - 1))) != 0
                : (prePlugInfo & (1 << (sizeof(int) * 8 - 1))) != 0;

            plugEnd += (nint)view->GapRelocationPairSize;

            byte* objectAddress = plug;
            while (objectAddress < plugEnd)
            {
                if (checkShortObject && (uint)((nuint)plugEnd - (nuint)objectAddress) < (uint)view->MinimumPrePinObjectSize)
                {
                    if (isPinned)
                    {
                        byte* savedPlugInfoStart = *(byte**)(pinnedPlugEntry + (nint)view->OffsetSavedPostPlugInfoStart);
                        byte* savedInfoToRelocate = pinnedPlugEntry + (nint)view->OffsetSavedPostPlugRelocation;
                        RelocateSavedShortReferences(view, postPlugInfo, savedPlugInfoStart, savedInfoToRelocate);
                    }
                    else
                    {
                        RelocatePrePlugInfo(view, pinnedPlugEntry, pinnedPlug);
                        byte* savedPlugInfoStart = pinnedPlug - (nint)view->PlugAndGapSize;
                        byte* savedInfoToRelocate = pinnedPlugEntry + (nint)view->OffsetSavedPrePlugRelocation;
                        RelocateSavedShortReferences(view, prePlugInfo, savedPlugInfoStart, savedInfoToRelocate);
                    }

                    break;
                }

                nuint objectSize = GetObjectSize(objectAddress);
                byte* nextObject = (byte*)((nuint)objectAddress +
                    ((objectSize + view->ObjectAlignment - 1) & ~(view->ObjectAlignment - 1)));
                if (nextObject >= plugEnd)
                {
                    byte* shortenedEnd = nextObject - (nint)view->PlugAndGapSize;
                    RelocateShortenedObject(view, objectAddress, objectSize, shortenedEnd, pinnedPlugEntry, isPinned);
                }
                else
                {
                    RelocateObject(view, objectAddress, objectSize);
                }

                Debug.Assert(objectSize != 0);
                objectAddress = nextObject;
            }
        }

        private static unsafe void RelocateShortenedObject(
            RelocateSurvivorsView* view,
            byte* objectAddress,
            nuint objectSize,
            byte* shortenedEnd,
            byte* pinnedPlugEntry,
            bool isPinned)
        {
            byte* pinnedPlug = *(byte**)(pinnedPlugEntry + (nint)view->OffsetMarkFirst);
            if (!isPinned)
            {
                RelocatePrePlugInfo(view, pinnedPlugEntry, pinnedPlug);
            }

            byte* savedPlugInfoStart = isPinned
                ? *(byte**)(pinnedPlugEntry + (nint)view->OffsetSavedPostPlugInfoStart)
                : pinnedPlug - (nint)view->PlugAndGapSize;
            byte* savedInfoToRelocate = isPinned
                ? pinnedPlugEntry + (nint)view->OffsetSavedPostPlugRelocation
                : pinnedPlugEntry + (nint)view->OffsetSavedPrePlugRelocation;

            if (!ContainsGCPointers(objectAddress))
            {
                return;
            }

            GCDescSlotEnumerator slots = default;
            slots.Initialize(
                GetMethodTable(objectAddress),
                objectAddress,
                objectSize,
                null,
                useStartAddress: false,
                (byte*)((nuint)objectAddress + objectSize - (nuint)sizeof(nuint)));

            while (slots.MoveNext())
            {
                byte** slot = slots.Current;
                if ((byte*)slot >= shortenedEnd)
                {
                    nuint index = ((nuint)slot - (nuint)savedPlugInfoStart) / (nuint)sizeof(byte*);
                    RelocateShortReference(view, slot, (byte**)(savedInfoToRelocate + (nint)(index * (nuint)sizeof(byte*))));
                }
                else
                {
                    RelocateSurvivorReference(view, slot);
                }
            }
        }

        private static unsafe void RelocateSavedShortReferences(
            RelocateSurvivorsView* view,
            int flags,
            byte* savedPlugInfoStart,
            byte* savedInfoToRelocate)
        {
            int maximumShortBits = (int)(view->GapRelocationPairSize / (nuint)sizeof(byte*));
            int shortBitStart = sizeof(int) * 8 - 1 - maximumShortBits;
            for (int bit = 0; bit < maximumShortBits; bit++)
            {
                if ((flags & (1 << (shortBitStart + bit))) != 0)
                {
                    byte** addressToSetCard = (byte**)savedPlugInfoStart + bit;
                    byte** addressToRelocate = (byte**)(savedInfoToRelocate + (nint)((nuint)bit * (nuint)sizeof(byte*)));
                    RelocateShortReference(view, addressToSetCard, addressToRelocate);
                }
            }
        }

        private static unsafe void RelocatePrePlugInfo(
            RelocateSurvivorsView* view,
            byte* pinnedPlugEntry,
            byte* pinnedPlug)
        {
            byte* prePlugStart = pinnedPlug - (nint)view->PlugAndGapSize + sizeof(byte*);
            prePlugStart = RelocateSurvivorAddress(view, prePlugStart);
            *(byte**)(pinnedPlugEntry + (nint)view->OffsetSavedPrePlugRelocationStart) = prePlugStart - sizeof(byte*);
        }

        private static unsafe void RelocateObject(RelocateSurvivorsView* view, byte* objectAddress, nuint objectSize)
        {
            if (!ContainsGCPointers(objectAddress))
            {
                return;
            }

            GCDescSlotEnumerator slots = default;
            slots.Initialize(
                GetMethodTable(objectAddress),
                objectAddress,
                objectSize,
                null,
                useStartAddress: false,
                (byte*)((nuint)objectAddress + objectSize - (nuint)sizeof(nuint)));

            while (slots.MoveNext())
            {
                RelocateSurvivorReference(view, slots.Current);
            }
        }

        private static unsafe void RelocateSurvivorReference(RelocateSurvivorsView* view, byte** slot)
        {
            *slot = RelocateSurvivorAddress(view, *slot);
            MarkDemotedReference(view, *slot, (byte*)slot);
        }

        private static unsafe void RelocateShortReference(
            RelocateSurvivorsView* view,
            byte** addressToSetCard,
            byte** addressToRelocate)
        {
            *addressToRelocate = RelocateSurvivorAddress(view, *addressToRelocate);
            MarkDemotedReference(view, *addressToRelocate, (byte*)addressToSetCard);
        }

        private static unsafe byte* RelocateSurvivorAddress(RelocateSurvivorsView* view, byte* oldAddress)
        {
            if (oldAddress < view->GcLow || oldAddress >= view->GcHigh)
            {
                return oldAddress;
            }

            nuint regionIndex = (nuint)oldAddress >> view->SegmentShift;
            byte regionInfo = view->RegionGenerationMap[regionIndex];
            if ((regionInfo & (view->RegionGenerationMask | view->RegionSipMask)) > view->CondemnedGeneration)
            {
                return oldAddress;
            }

            return RelocateAddress(oldAddress, view->LowestAddress, view->BrickTable, view->BrickSize);
        }

        private static unsafe void MarkDemotedReference(
            RelocateSurvivorsView* view,
            byte* referencedObject,
            byte* parentObject)
        {
            if (referencedObject < view->LowestAddress || referencedObject >= view->HighestAddress)
            {
                return;
            }

            nuint regionIndex = (nuint)referencedObject >> view->SegmentShift;
            if ((view->RegionGenerationMap[regionIndex] & view->RegionDemotedMask) != 0)
            {
                SetCard(view->CardTable, view->CardBundleTable, view->CardBundleSize, false, (nuint)parentObject / view->CardSize);
            }
        }

        private static unsafe byte* RelocateAddress(
            byte* oldAddress,
            byte* lowestAddress,
            short* brickTable,
            nuint brickSize)
        {
            nuint brick = ((nuint)oldAddress - (nuint)lowestAddress) / brickSize;
            int brickEntry = brickTable[brick];
            if (brickEntry == 0)
            {
                return oldAddress;
            }

            while (true)
            {
                while (brickEntry < 0)
                {
                    brick = unchecked((nuint)((nint)brick + brickEntry));
                    brickEntry = brickTable[brick];
                }

                byte* node = (byte*)((nuint)lowestAddress + brick * brickSize + (nuint)(brickEntry - 1));
                byte* foundNode = TreeSearch(node, oldAddress);
                if (foundNode <= oldAddress)
                {
                    return oldAddress + NodeRelocationDistance(foundNode);
                }

                if (NodeIsLeft(foundNode))
                {
                    return oldAddress + NodeRelocationDistance(foundNode) + (nint)NodeGapSize(foundNode);
                }

                brick--;
                brickEntry = brickTable[brick];
            }
        }

        private static unsafe byte* TreeSearch(byte* tree, byte* oldAddress)
        {
            byte* candidate = null;
            while (true)
            {
                if (tree < oldAddress)
                {
                    short rightChild = *(short*)(tree - (nint)(2 * sizeof(nuint)) + sizeof(short));
                    if (rightChild == 0)
                    {
                        break;
                    }

                    Debug.Assert(candidate is null || candidate < tree);
                    candidate = tree;
                    tree += rightChild;
                }
                else if (tree > oldAddress)
                {
                    short leftChild = *(short*)(tree - (nint)(2 * sizeof(nuint)));
                    if (leftChild == 0)
                    {
                        break;
                    }

                    tree += leftChild;
                }
                else
                {
                    break;
                }
            }

            return tree <= oldAddress ? tree : candidate is not null ? candidate : tree;
        }

        // These offsets match the default native plug headers; the native caller excludes FEATURE_STRUCTALIGN.
        private static unsafe nint NodeRelocationDistance(byte* node)
        {
            return *(nint*)(node - (nint)(3 * sizeof(nuint))) & ~(nint)3;
        }

        private static unsafe bool NodeIsLeft(byte* node)
        {
            return (*(nint*)(node - (nint)(3 * sizeof(nuint))) & 2) != 0;
        }

        private static unsafe nuint NodeGapSize(byte* node)
        {
            return *(nuint*)(node - (nint)(4 * sizeof(nuint)));
        }
    }
}
