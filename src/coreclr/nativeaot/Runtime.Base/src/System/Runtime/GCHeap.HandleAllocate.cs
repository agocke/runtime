// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Allocates and frees the handles in a segment of the handle table, see handletablecore.cpp. The blocks of each handle type
    // are in a circular chain, and the ones that aren't in use are in a free list. All of this is under the lock of the table.
    internal static partial class RuntimeExports
    {
        private const int MaxInternalHandleTypes = 13;
        private const byte HandleTypeDataBlock = MaxInternalHandleTypes - 1;
        private const byte InvalidHandleType = 0xff;
        private const uint HandleFlagExtraInfo = 1;
        private const int HandlesPerMask = 32;
        private const byte SegmentResortChains = 1;
        private const byte SegmentNeedsScavenging = 2;

        // The offsets in the header of a segment, see _TableSegmentHeader.
        private static int OffsetHandleTails => OffsetHandleUserData + 2 * HandleBlocksPerSegment;

        private static int OffsetHandleFreeCounts => OffsetHandleTails + 2 * MaxInternalHandleTypes;

        private static unsafe int OffsetHandleSegmentFlags =>
            OffsetHandleFreeCounts + MaxInternalHandleTypes * sizeof(uint) + 2 * sizeof(void*);

        // Returns the number of handles that were allocated.
        [RuntimeExport("RhpGCHeapAllocateHandlesInSegment")]
        internal static unsafe uint RhpGCHeapAllocateHandlesInSegment(byte* segment, uint type, nuint** handles, uint count)
        {
            uint allocated = AllocateHandlesFromTypeChain(segment, type, handles, count);
            if (allocated < count)
            {
                allocated += AllocateHandlesFromFreeList(segment, type, handles + (nint)allocated, count - allocated);
            }

            return allocated;
        }

        // Frees the handles at the start of the array that are in this segment, and returns the number of them. This works best
        // for a sorted array.
        [RuntimeExport("RhpGCHeapFreeHandlesInSegment")]
        internal static unsafe uint RhpGCHeapFreeHandlesInSegment(byte* segment, uint type, nuint** handles, uint count)
        {
            nuint firstHandle = (nuint)HandleBlockValues(segment, 0);
            nuint lastHandle = (nuint)segment + HandleSegmentSize;
            bool scanForFreeBlocks = false;
            uint actuallyFreed = 0;
            uint freed = 0;
            do
            {
                nuint handle = (nuint)handles[freed];
                if (handle < firstHandle || handle >= lastHandle)
                {
                    break;
                }

                uint block = (uint)((handle - firstHandle) / (nuint)(sizeof(void*) * HandlesPerBlock));
                Debug.Assert(HandleBlockTypes(segment)[block] == type);
                freed += FreeHandlesInBlock(
                    segment, block, handles + (nint)freed, count - freed, ref actuallyFreed, ref scanForFreeBlocks);
            }
            while (freed < count);

            HandleFreeCounts(segment)[type] += actuallyFreed;
            if (scanForFreeBlocks && RemoveFreeHandleBlocks(segment, type))
            {
                // There are free blocks that are locked, so they have to be removed later.
                *HandleSegmentFlags(segment) |= SegmentResortChains | SegmentNeedsScavenging;
            }

            return freed;
        }

        // Sorts the block chains for scanning, and sorts the free list to combat fragmentation.
        [RuntimeExport("RhpGCHeapResortHandleChains")]
        internal static unsafe void RhpGCHeapResortHandleChains(byte* segment)
        {
            byte* flags = HandleSegmentFlags(segment);
            byte* types = HandleBlockTypes(segment);
            byte* allocation = HandleAllocationChains(segment);
            *flags &= unchecked((byte)~SegmentResortChains);
            bool scavenged = false;
            if ((*flags & SegmentNeedsScavenging) != 0)
            {
                *flags &= unchecked((byte)~SegmentNeedsScavenging);
                scavenged = true;
                ScavengeHandleBlocks(segment);
            }

            byte* heads = stackalloc byte[MaxInternalHandleTypes];
            byte* newTails = stackalloc byte[MaxInternalHandleTypes];
            for (int type = 0; type < MaxInternalHandleTypes; type++)
            {
                heads[type] = InvalidHandleBlock;
                newTails[type] = InvalidHandleBlock;
            }

            // Rebuild all of the chains from the end, so that they are in ascending order.
            byte freeList = InvalidHandleBlock;
            int emptyLine = HandleBlocksPerSegment;
            bool contiguousWithFreeList = true;
            for (int block = HandleBlocksPerSegment - 1; block >= 0; block--)
            {
                byte type = types[block];
                if (type != InvalidHandleType)
                {
                    contiguousWithFreeList = false;
                    Debug.Assert(type < MaxInternalHandleTypes);
                    if (newTails[type] == InvalidHandleBlock)
                    {
                        newTails[type] = (byte)block;
                    }

                    allocation[block] = heads[type];
                    heads[type] = (byte)block;
                }
                else
                {
                    if (contiguousWithFreeList)
                    {
                        emptyLine = block;
                    }

                    allocation[block] = freeList;
                    freeList = (byte)block;
                }
            }

            byte* tails = HandleChainTails(segment);
            byte* hints = HandleChainHints(segment);
            for (int type = 0; type < MaxInternalHandleTypes; type++)
            {
                byte head = heads[type];
                if (head != InvalidHandleBlock)
                {
                    tails[type] = newTails[type];
                    allocation[newTails[type]] = head;

                    // The hint might refer to a block that was freed.
                    if (types[hints[type]] != type)
                    {
                        hints[type] = head;
                    }
                }
                else if (tails[type] != InvalidHandleBlock)
                {
                    Debug.Assert(scavenged);
                    tails[type] = InvalidHandleBlock;
                    hints[type] = InvalidHandleBlock;
                }
            }

            *HandleFreeList(segment) = freeList;
            *HandleEmptyLine(segment) = (byte)emptyLine;
        }

        // Marks the public blocks that are empty and not locked as free. The caller rebuilds the chains.
        private static unsafe void ScavengeHandleBlocks(byte* segment)
        {
            byte* types = HandleBlockTypes(segment);
            bool cleanupUserData = false;
            uint last = *HandleEmptyLine(segment);
            for (uint block = 0; block < last; block++)
            {
                byte type = types[block];
                if (type >= HandleTypeDataBlock || HandleFreeMasks(segment)[block] != ulong.MaxValue ||
                    HandleBlockLocks(segment)[block] != 0)
                {
                    continue;
                }

                cleanupUserData |= DetachHandleUserData(segment, block);
                types[block] = InvalidHandleType;
                HandleFreeCounts(segment)[type] -= HandlesPerBlock;
            }

            if (cleanupUserData)
            {
                RemoveFreeHandleBlocks(segment, HandleTypeDataBlock);
            }
        }

        // Unlocks the block with the user data so that it can be reclaimed.
        private static unsafe bool DetachHandleUserData(byte* segment, uint block)
        {
            byte* userData = segment + OffsetHandleUserData;
            byte dataBlock = userData[block];
            if (dataBlock == InvalidHandleBlock)
            {
                return false;
            }

            Debug.Assert(HandleBlockLocks(segment)[dataBlock] > 0);
            HandleBlockLocks(segment)[dataBlock]--;
            userData[block] = InvalidHandleBlock;
            return true;
        }

        // Moves the empty blocks of a type to the free list. Returns true if some of them have to stay because they are locked.
        private static unsafe bool RemoveFreeHandleBlocks(byte* segment, uint type)
        {
            byte* allocation = HandleAllocationChains(segment);
            byte* tails = HandleChainTails(segment);
            byte* hints = HandleChainHints(segment);
            uint previous = tails[type];
            if (previous == InvalidHandleBlock)
            {
                return false;
            }

            bool scavengeLater = false;
            bool cleanupUserData = false;
            uint start = allocation[previous];
            uint block = start;
            uint removed = 0;

            // Preserve the relative order of the freed blocks until the free list is sorted again.
            uint firstFreed = InvalidHandleBlock;
            uint lastFreed = InvalidHandleBlock;
            while (true)
            {
                uint next = allocation[block];
                if (HandleFreeMasks(segment)[block] == ulong.MaxValue)
                {
                    if (HandleBlockLocks(segment)[block] != 0)
                    {
                        scavengeLater = true;
                    }
                    else
                    {
                        cleanupUserData |= DetachHandleUserData(segment, block);
                        HandleBlockTypes(segment)[block] = InvalidHandleType;
                        if (firstFreed == InvalidHandleBlock)
                        {
                            firstFreed = block;
                        }
                        else
                        {
                            allocation[lastFreed] = (byte)block;
                        }

                        lastFreed = block;
                        if (previous != block)
                        {
                            allocation[previous] = (byte)next;
                            if (tails[type] == block)
                            {
                                tails[type] = (byte)previous;
                            }

                            if (hints[type] == block)
                            {
                                hints[type] = (byte)next;
                            }

                            block = previous;
                        }
                        else
                        {
                            // This is the last block in the chain.
                            Debug.Assert(next == start);
                            allocation[block] = InvalidHandleBlock;
                            tails[type] = InvalidHandleBlock;
                            hints[type] = InvalidHandleBlock;
                        }

                        removed++;
                    }
                }

                if (next == start)
                {
                    break;
                }

                if (start == lastFreed)
                {
                    start = next;
                }

                previous = block;
                block = next;
            }

            if (removed != 0)
            {
                allocation[lastFreed] = *HandleFreeList(segment);
                *HandleFreeList(segment) = (byte)firstFreed;
                HandleFreeCounts(segment)[type] -= removed * HandlesPerBlock;
                *HandleSegmentFlags(segment) |= SegmentResortChains;
                if (cleanupUserData)
                {
                    RemoveFreeHandleBlocks(segment, HandleTypeDataBlock);
                }
            }

            return scavengeLater;
        }

        // Moves a block from the free list to the chain of a type, with a block for the user data if the type has that. Returns
        // InvalidHandleBlock if there aren't any blocks.
        private static unsafe uint InsertHandleBlockFromFreeList(byte* segment, uint type, bool updateHint)
        {
            uint* typeFlags = *(uint**)(segment + OffsetHandleSegmentFlags - sizeof(void*));
            if ((typeFlags[type] & HandleFlagExtraInfo) == 0)
            {
                return LinkHandleBlockFromFreeList(segment, type, updateHint);
            }

            // Both of the blocks have to be in this segment.
            uint block = *HandleFreeList(segment);
            if (block == InvalidHandleBlock || HandleAllocationChains(segment)[block] == InvalidHandleBlock)
            {
                return InvalidHandleBlock;
            }

            uint dataBlock = LinkHandleBlockFromFreeList(segment, HandleTypeDataBlock, false);
            block = LinkHandleBlockFromFreeList(segment, type, updateHint);
            if (block != InvalidHandleBlock && dataBlock != InvalidHandleBlock)
            {
                // No handles are allocated in a data block, so it looks empty. Lock it so that it isn't reclaimed.
                (segment + OffsetHandleUserData)[block] = (byte)dataBlock;
                Debug.Assert(HandleBlockLocks(segment)[dataBlock] < byte.MaxValue);
                HandleBlockLocks(segment)[dataBlock]++;
                return block;
            }

            // This only happens if memory couldn't be committed.
            if (block != InvalidHandleBlock)
            {
                RemoveFreeHandleBlocks(segment, type);
            }

            if (dataBlock != InvalidHandleBlock)
            {
                RemoveFreeHandleBlocks(segment, HandleTypeDataBlock);
            }

            return InvalidHandleBlock;
        }

        private static unsafe uint LinkHandleBlockFromFreeList(byte* segment, uint type, bool updateHint)
        {
            byte block = *HandleFreeList(segment);
            if (block == InvalidHandleBlock)
            {
                return InvalidHandleBlock;
            }

            if (block >= *HandleEmptyLine(segment))
            {
                byte* commitLine = HandleEmptyLine(segment) + 1;
                byte* decommitLine = commitLine + 1;
                uint oldCommitLine = *commitLine;
                if (block >= oldCommitLine)
                {
                    nuint committed = InternalCalls.RhpGCHeapCommitHandlePage((byte*)HandleBlockValues(segment, oldCommitLine));
                    if (committed == 0)
                    {
                        return InvalidHandleBlock;
                    }

                    *decommitLine = (byte)oldCommitLine;
                    *commitLine = unchecked((byte)(oldCommitLine + committed / (nuint)(sizeof(void*) * HandlesPerBlock)));
                }

                *HandleEmptyLine(segment) = (byte)(block + 1);
            }

            byte* allocation = HandleAllocationChains(segment);
            byte* tails = HandleChainTails(segment);
            *HandleFreeList(segment) = allocation[block];
            uint oldTail = tails[type];
            if (oldTail == InvalidHandleBlock)
            {
                allocation[block] = block;
                updateHint = true;
            }
            else
            {
                allocation[block] = allocation[oldTail];
                allocation[oldTail] = block;
                *HandleSegmentFlags(segment) |= SegmentResortChains;
            }

            HandleBlockTypes(segment)[block] = (byte)type;
            tails[type] = block;
            if (updateHint)
            {
                HandleChainHints(segment)[type] = block;
            }

            HandleFreeCounts(segment)[type] += HandlesPerBlock;
            return block;
        }

        // Allocates handles from the blocks that the type already has.
        private static unsafe uint AllocateHandlesFromTypeChain(byte* segment, uint type, nuint** handles, uint count)
        {
            uint* freeCount = HandleFreeCounts(segment) + (nint)type;
            if (count > *freeCount)
            {
                count = *freeCount;
            }

            if (count == 0)
            {
                return 0;
            }

            uint remaining = count;
            uint block = HandleChainHints(segment)[type];
            uint first = block;
            while (true)
            {
                uint allocated = AllocateHandlesInBlock(segment, block, handles, remaining);
                remaining -= allocated;
                handles += (nint)allocated;
                if (remaining == 0)
                {
                    HandleChainHints(segment)[type] = (byte)block;
                    break;
                }

                block = HandleAllocationChains(segment)[block];
                if (block == first)
                {
                    // The free count is wrong.
                    Debug.Assert(false);
                    count -= remaining;
                    break;
                }
            }

            *freeCount -= count;
            return count;
        }

        // Allocates handles from new blocks.
        private static unsafe uint AllocateHandlesFromFreeList(byte* segment, uint type, nuint** handles, uint count)
        {
            uint allocated = 0;
            do
            {
                uint block = InsertHandleBlockFromFreeList(segment, type, allocated == 0);
                if (block == InvalidHandleBlock)
                {
                    break;
                }

                Debug.Assert(HandleFreeMasks(segment)[block] == ulong.MaxValue);
                allocated += AllocateHandlesInBlock(segment, block, handles + (nint)allocated, count - allocated);
            }
            while (allocated < count);

            HandleFreeCounts(segment)[type] -= allocated;
            return allocated;
        }

        private static unsafe uint AllocateHandlesInBlock(byte* segment, uint block, nuint** handles, uint count)
        {
            nuint* values = HandleBlockValues(segment, block);
            ulong freeMask = HandleFreeMasks(segment)[block];
            uint allocated = 0;
            int index = 0;
            while (freeMask != 0 && allocated < count)
            {
                // Skip 8 used handles at once.
                if ((byte)(freeMask >> index) == 0)
                {
                    index += 8;
                    continue;
                }

                ulong freeBit = 1ul << index;
                if ((freeMask & freeBit) != 0)
                {
                    handles[allocated] = values + index;
                    allocated++;
                    freeMask &= ~freeBit;
                }

                index++;
            }

            HandleFreeMasks(segment)[block] = freeMask;
            return allocated;
        }

        // Frees the handles at the start of the array that are in this block.
        private static unsafe uint FreeHandlesInBlock(
            byte* segment, uint block, nuint** handles, uint count, ref uint actuallyFreed, ref bool scanForFreeBlocks)
        {
            nuint* values = HandleBlockValues(segment, block);
            nuint* userData = null;
            if ((segment + OffsetHandleUserData)[block] != InvalidHandleBlock)
            {
                userData = HandleBlockUserData(segment, block);
            }

            uint* masks = (uint*)(HandleFreeMasks(segment) + (nint)block);
            bool touchedMasksAreFree = true;
            uint freed = 0;
            do
            {
                nuint* handle = handles[freed];
                if (handle < values || handle >= values + HandlesPerBlock)
                {
                    break;
                }

                // Free the following handles in the same mask as well.
                uint maskIndex = (uint)(handle - values) / HandlesPerMask;
                nuint* firstInMask = values + (nint)(maskIndex * HandlesPerMask);
                uint freeMask = masks[maskIndex];
                do
                {
                    handle = handles[freed];
                    if (handle < firstInMask || handle >= firstInMask + HandlesPerMask)
                    {
                        break;
                    }

                    Debug.Assert(IsNullOrDestroyedHandle(*handle));
                    if (userData is not null)
                    {
                        userData[handle - values] = 0;
                    }

                    uint freeBit = 1u << (int)(handle - firstInMask);
                    if ((freeMask & freeBit) != 0)
                    {
                        // This handle was already free. Don't count it twice.
                        Debug.Assert(false);
                    }
                    else
                    {
                        actuallyFreed++;
                    }

                    freeMask |= freeBit;
                    freed++;
                }
                while (freed < count);

                masks[maskIndex] = freeMask;
                touchedMasksAreFree &= freeMask == uint.MaxValue;
            }
            while (freed < count);

            if (touchedMasksAreFree && HandleBlockLocks(segment)[block] == 0)
            {
                scanForFreeBlocks = true;
            }

            return freed;
        }

        private static unsafe byte* HandleAllocationChains(byte* segment) => segment + HandleBlocksPerSegment * ClumpsPerBlock;

        private static unsafe ulong* HandleFreeMasks(byte* segment) =>
            (ulong*)(segment + HandleBlocksPerSegment * (ClumpsPerBlock + 1));

        private static unsafe byte* HandleBlockTypes(byte* segment) => segment + OffsetHandleBlockTypes;

        private static unsafe byte* HandleBlockLocks(byte* segment) => segment + OffsetHandleUserData + HandleBlocksPerSegment;

        private static unsafe byte* HandleChainTails(byte* segment) => segment + OffsetHandleTails;

        private static unsafe byte* HandleChainHints(byte* segment) => segment + OffsetHandleTails + MaxInternalHandleTypes;

        private static unsafe uint* HandleFreeCounts(byte* segment) => (uint*)(segment + OffsetHandleFreeCounts);

        private static unsafe byte* HandleSegmentFlags(byte* segment) => segment + OffsetHandleSegmentFlags;

        private static unsafe byte* HandleFreeList(byte* segment) => segment + OffsetHandleSegmentFlags + 1;

        // The commit line and the decommit line follow the empty line.
        private static unsafe byte* HandleEmptyLine(byte* segment) => segment + OffsetHandleSegmentFlags + 2;
    }
}
