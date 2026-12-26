// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Scans and ages blocks of the handle table, see handletablescan.cpp. The handle table stores the lowest generation that
    // the handles of a clump can refer to in a byte. The 4 clumps of a block are processed in parallel.
    internal static partial class RuntimeExports
    {
        private const int HandlesPerClump = 16;
        private const int ClumpsPerBlock = 4;
        private const int HandlesPerBlock = HandlesPerClump * ClumpsPerBlock;
        private const int HandleSegmentSize = 0x10000;
        private const int HandleSegmentHeaderSize = 0x1000;
        private const byte InvalidHandleBlock = 0xff;
        private const byte HandleTypeDependent = 6;
        private const uint HandleScanFlagAge = 1;
        private const byte HandleTypeWeakInteriorPointer = 10;
        private const nuint DestroyedHandleValue = 7;
        private const uint PromoteFlagPinned = 2;

        // The scan procedures that are implemented here, see handletablepriv.h. Other values are native procedures.
        private const nuint ScanProcedurePromote = 1;
        private const nuint ScanProcedurePin = 2;
        private const nuint ScanProcedureCheckPromoted = 3;
        private const nuint ScanProcedurePromoteDependent = 4;
        private const nuint ScanProcedureClearDependent = 5;
        private const nuint ScanProcedureUpdateDependent = 6;
        private const nuint ScanProcedureUpdateWeakInterior = 7;

        // The operations on a range of blocks, see handletablepriv.h.
        private const nuint BlockOperationScan = 1;
        private const nuint BlockOperationScanEphemeral = 2;
        private const nuint BlockOperationAge = 3;
        private const nuint BlockOperationAgeEphemeral = 4;
        private const nuint BlockOperationResetAges = 5;
        private const nuint BlockOperationVerify = 6;
        private const nuint BlockOperationLock = 7;
        private const nuint BlockOperationUnlock = 8;
        private const nuint BlockOperationQueue = 9;

        private const int HandleScanQueueNodeCapacity = 30;

        private const int HandleMaxGeneration = 2;
        private const uint ClumpMaxAge = 0x3f;
        private const uint ClumpAgeClamp = 0x3f3f3f3f;
        private const uint ClumpAgeMaskBits = 0x40404040;
        private const uint FullGcAgeMask = unchecked(1 + 0x3e3e3e3e + ~0x80808080);

        // Corresponds to ScanCallbackInfo.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct HandleScanInfo
        {
            internal byte* CurrentSegment;
            internal uint Flags;
            internal int EnumerateUserData;
            internal nuint ScanProcedure;
            internal nuint Parameter1;
            internal nuint Parameter2;
            internal uint AgeMask;
            internal uint BlocksScanned;
            internal uint BlocksScannedNonTrivially;
            internal uint HandleSlotsScanned;
            internal uint HandlesActuallyScanned;
        }

        // Corresponds to AsyncScanInfo.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct HandleScanQueue
        {
            internal HandleScanInfo* Info;
            internal void* SegmentIterator;
            internal nuint BlockOperation;
            internal HandleScanQueueNode* Head;
            internal HandleScanQueueNode* Tail;
        }

        // Corresponds to ScanQNode.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct HandleScanQueueNode
        {
            internal HandleScanQueueNode* Next;
            internal uint EntryCount;

            // Pairs of a block and the number of blocks.
            internal fixed uint Ranges[2 * HandleScanQueueNodeCapacity];
        }

        // Corresponds to the start of DhContext.
        [StructLayout(LayoutKind.Sequential)]
        internal struct DependentHandleContext
        {
            internal byte HasUnpromotedPrimaries;
            internal byte HasPromoted;
        }

        // The offsets in the header of a segment, see _TableSegmentHeader.
        private static unsafe int HandleBlocksPerSegment =>
            (HandleSegmentSize - HandleSegmentHeaderSize) / (sizeof(void*) * HandlesPerBlock);

        // The generations, the allocation chains, and the free masks are before the types.
        private static int OffsetHandleBlockTypes =>
            HandleBlocksPerSegment * (ClumpsPerBlock + 1 + HandlesPerBlock / 8);

        private static int OffsetHandleUserData => OffsetHandleBlockTypes + HandleBlocksPerSegment;

        // An age mask consists of bytes with the next older generation.
        [RuntimeExport("RhpGCHeapBuildHandleAgeMask")]
        internal static uint RhpGCHeapBuildHandleAgeMask(uint generation, uint maxGeneration)
        {
            if (generation == maxGeneration)
            {
                generation = ClumpMaxAge;
            }

            generation++;
            if (generation > ClumpMaxAge)
            {
                generation = ClumpMaxAge;
            }

            return unchecked(1 + generation * 0x01010101 + ~0x80808080);
        }

        // Applies an operation to the blocks of a segment that have one of the types. The queue is for asynchronous scans.
        [RuntimeExport("RhpGCHeapScanHandleSegment")]
        internal static unsafe void RhpGCHeapScanHandleSegment(
            byte* segment, uint* types, uint typeCount, nuint operation, HandleScanInfo* info, HandleScanQueue* queue)
        {
            Debug.Assert(typeCount != 0);
            if (typeCount == 1)
            {
                ScanHandleTypeChain(segment, types[0], operation, info, queue);
                return;
            }

            uint includedTypes = 0;
            for (uint i = 0; i < typeCount; i++)
            {
                Debug.Assert(types[i] < MaxInternalHandleTypes);
                includedTypes |= 1u << (int)types[i];
            }

            // All of the blocks that are in use are before the empty line.
            uint limit = *HandleEmptyLine(segment);
            for (uint block = 0; block < limit; block++)
            {
                if (!IsHandleBlockIncluded(segment, block, includedTypes))
                {
                    continue;
                }

                uint first = block;
                do
                {
                    block++;
                }
                while (block < limit && IsHandleBlockIncluded(segment, block, includedTypes));

                ProcessHandleBlocks(segment, first, block - first, operation, info, queue);
            }
        }

        // Applies an operation to the blocks that are in the queue. Unlocking them also removes them from the queue.
        [RuntimeExport("RhpGCHeapProcessHandleScanQueue")]
        internal static unsafe void RhpGCHeapProcessHandleScanQueue(HandleScanQueue* queue, nuint operation)
        {
            if (queue->Tail is null)
            {
                return;
            }

            HandleScanInfo* info = queue->Info;
            for (HandleScanQueueNode* node = queue->Head; node is not null; node = node->Next)
            {
                for (uint i = 0; i < node->EntryCount; i++)
                {
                    ProcessHandleBlocks(
                        info->CurrentSegment, node->Ranges[2 * i], node->Ranges[2 * i + 1], operation, info, null);
                }

                if (operation == BlockOperationUnlock)
                {
                    node->EntryCount = 0;
                }
            }
        }

        // The blocks of a type are in a circular chain. Combines the ones that are consecutive.
        private static unsafe void ScanHandleTypeChain(
            byte* segment, uint type, nuint operation, HandleScanInfo* info, HandleScanQueue* queue)
        {
            Debug.Assert(type < MaxInternalHandleTypes);
            byte* chains = HandleAllocationChains(segment);
            uint block = HandleChainTails(segment)[type];
            if (block == InvalidHandleBlock)
            {
                return;
            }

            block = chains[block];
            uint head = block;
            do
            {
                uint last;
                uint next = block;
                do
                {
                    last = next + 1;
                    next = chains[next];
                }
                while (next == last && next != head);

                ProcessHandleBlocks(segment, block, last - block, operation, info, queue);
                block = next;
            }
            while (block != head);
        }

        // The type of a free block is invalid.
        private static unsafe bool IsHandleBlockIncluded(byte* segment, uint block, uint includedTypes)
        {
            byte type = HandleBlockTypes(segment)[block];
            Debug.Assert(type is < MaxInternalHandleTypes or InvalidHandleType);
            return type != InvalidHandleType && (includedTypes & (1u << type)) != 0;
        }

        private static unsafe void ProcessHandleBlocks(
            byte* segment, uint block, uint count, nuint operation, HandleScanInfo* info, HandleScanQueue* queue)
        {
            switch (operation)
            {
                case BlockOperationScan:
                    ScanHandleBlocks(segment, block, count, info);
                    break;

                case BlockOperationScanEphemeral:
                    ScanHandleBlocksEphemeral(segment, block, count, info);
                    break;

                case BlockOperationAge:
                    AgeHandleBlocks(segment, block, count, FullGcAgeMask);
                    break;

                case BlockOperationAgeEphemeral:
                    AgeHandleBlocks(segment, block, count, info->AgeMask);
                    break;

                case BlockOperationResetAges:
                    ResetHandleBlockAges(segment, block, count, info);
                    break;

                case BlockOperationVerify:
                    VerifyHandleBlocks(segment, block, count);
                    break;

                case BlockOperationLock:
                    for (uint i = block; i < block + count; i++)
                    {
                        Debug.Assert(HandleBlockLocks(segment)[i] < byte.MaxValue);
                        HandleBlockLocks(segment)[i]++;
                    }

                    break;

                case BlockOperationUnlock:
                    for (uint i = block; i < block + count; i++)
                    {
                        Debug.Assert(HandleBlockLocks(segment)[i] > 0);
                        HandleBlockLocks(segment)[i]--;
                    }

                    break;

                default:
                    Debug.Assert(operation == BlockOperationQueue);
                    QueueHandleBlocks(queue, block, count);
                    break;
            }
        }

        // Asynchronous scans aren't guaranteed to enumerate all of the handles, because the table can change during them. So
        // if there is no memory for the queue, it is fine to skip the blocks. A synchronous scan follows.
        private static unsafe void QueueHandleBlocks(HandleScanQueue* queue, uint block, uint count)
        {
            HandleScanQueueNode* node = queue->Tail;
            if (node is null)
            {
                node = queue->Head;
            }
            else if (node->EntryCount >= HandleScanQueueNodeCapacity)
            {
                if (node->Next is null)
                {
                    HandleScanQueueNode* newNode = InternalCalls.RhpGCHeapAllocateHandleScanQueueNode();
                    if (newNode is null)
                    {
                        return;
                    }

                    node->Next = newNode;
                }

                node = node->Next;
            }

            uint entry = node->EntryCount++;
            node->Ranges[2 * entry] = block;
            node->Ranges[2 * entry + 1] = count;
            queue->Tail = node;
        }

        private static unsafe void ScanHandleBlocks(byte* segment, uint block, uint count, HandleScanInfo* info)
        {
            if (info->EnumerateUserData != 0)
            {
                for (uint i = block; i < block + count; i++)
                {
                    ScanHandles(HandleBlockValues(segment, i), HandlesPerBlock, HandleBlockUserData(segment, i), info);
                }
            }
            else
            {
                ScanHandles(HandleBlockValues(segment, block), count * HandlesPerBlock, null, info);
            }

            if ((info->Flags & HandleScanFlagAge) != 0)
            {
                AgeHandleBlocks(segment, block, count, FullGcAgeMask);
            }

            info->BlocksScannedNonTrivially += count;
            info->BlocksScanned += count;
        }

        // Scans the handles in the clumps that can refer to the condemned generations.
        private static unsafe void ScanHandleBlocksEphemeral(byte* segment, uint block, uint count, HandleScanInfo* info)
        {
            uint* generations = (uint*)segment;
            for (uint i = block; i < block + count; i++)
            {
                uint clumpMask = ComputeClumpMask(generations[i], info->AgeMask);
                if (clumpMask == 0)
                {
                    continue;
                }

                if ((info->Flags & HandleScanFlagAge) != 0)
                {
                    generations[i] = AgeClumps(generations[i], clumpMask);
                }

                nuint* values = HandleBlockValues(segment, i);
                nuint* userData = info->EnumerateUserData != 0 ? HandleBlockUserData(segment, i) : null;
                for (; clumpMask != 0; clumpMask >>= 8)
                {
                    if ((byte)clumpMask != 0)
                    {
                        ScanHandles(values, HandlesPerClump, userData, info);
                    }

                    values += HandlesPerClump;
                    if (userData is not null)
                    {
                        userData += HandlesPerClump;
                    }
                }

                info->BlocksScannedNonTrivially++;
            }

            info->BlocksScanned += count;
        }

        // Sets the ages of the clumps that can refer to the condemned generations to the lowest generation that they do refer
        // to. This is for GCs that demote. Most handles refer to objects that aren't demoted, so they still have to be aged.
        private static unsafe void ResetHandleBlockAges(byte* segment, uint block, uint count, HandleScanInfo* info)
        {
            for (uint i = block; i < block + count; i++)
            {
                uint clumpMask = ComputeClumpMask(((uint*)segment)[i], info->AgeMask);
                if (clumpMask == 0)
                {
                    continue;
                }

                nuint* values = HandleBlockValues(segment, i);
                nuint* secondaries = null;
                if (segment[OffsetHandleBlockTypes + (nint)i] == HandleTypeDependent)
                {
                    secondaries = HandleBlockUserData(segment, i);
                }

                byte* clumpAge = segment + (nint)(i * ClumpsPerBlock);
                for (int first = 0; clumpMask != 0; clumpMask >>= 8, first += HandlesPerClump, clumpAge++)
                {
                    if ((byte)clumpMask == 0)
                    {
                        continue;
                    }

                    int minAge = (int)ClumpMaxAge;
                    for (int j = first; j < first + HandlesPerClump; j++)
                    {
                        nuint value = ReadVolatile(&values[j]);
                        if (IsNullOrDestroyedHandle(value))
                        {
                            continue;
                        }

                        minAge = MinHandleAge(minAge, value);
                        if (secondaries is not null)
                        {
                            nuint secondary = ReadVolatile(&secondaries[j]);
                            if (secondary != 0)
                            {
                                minAge = MinHandleAge(minAge, secondary);
                            }
                        }
                    }

                    Debug.Assert((uint)minAge <= byte.MaxValue);
                    *clumpAge = (byte)minAge;
                }
            }
        }

        // Checks that no handle refers to an object that is younger than the age of its clump, and the objects themselves.
        private static unsafe void VerifyHandleBlocks(byte* segment, uint block, uint count)
        {
            for (uint i = block; i < block + count; i++)
            {
                byte type = HandleBlockTypes(segment)[i];
                nuint* values = HandleBlockValues(segment, i);
                nuint* userData = segment[OffsetHandleUserData + (nint)i] == InvalidHandleBlock
                    ? null
                    : HandleBlockUserData(segment, i);
                for (int j = 0; j < HandlesPerBlock; j++)
                {
                    nuint value = ReadVolatile(&values[j]);
                    if (IsNullOrDestroyedHandle(value))
                    {
                        continue;
                    }

                    InternalCalls.RhpGCHeapVerifyHandleObject((byte*)value);
                    int clumpAge = segment[(nint)(i * ClumpsPerBlock) + j / HandlesPerClump];
                    int age = InternalCalls.RhpGCHeapGetHandleAge((byte*)value);
                    if (clumpAge >= (int)ClumpMaxAge || (clumpAge > age && age < HandleMaxGeneration))
                    {
                        InternalCalls.RhpGCHeapHandleTableCorrupted();
                    }

                    if (userData is null)
                    {
                        continue;
                    }

                    if (type == HandleTypeDependent)
                    {
                        nuint secondary = ReadVolatile(&userData[j]);
                        if (secondary != 0)
                        {
                            InternalCalls.RhpGCHeapVerifyHandleObject((byte*)secondary);
                        }
                    }
                    else if (type == HandleTypeWeakInteriorPointer)
                    {
                        nuint interior = *(nuint*)userData[j];
                        if (interior < value || interior >= value + GetObjectSize((byte*)value))
                        {
                            InternalCalls.RhpGCHeapHandleTableCorrupted();
                        }
                    }
                }
            }
        }

        private static unsafe void ScanHandles(nuint* values, uint count, nuint* userData, HandleScanInfo* info)
        {
            info->HandleSlotsScanned += count;
            for (uint i = 0; i < count; i++)
            {
                if (IsNullOrDestroyedHandle(ReadVolatile(&values[i])))
                {
                    continue;
                }

                info->HandlesActuallyScanned++;
                ScanHandle(info, &values[i], userData is null ? null : &userData[i]);
            }
        }

        // The first parameter of a scan procedure is the ScanContext, and the second one is the promote_func if there is one.
        private static unsafe void ScanHandle(HandleScanInfo* info, nuint* handle, nuint* userData)
        {
            nuint context = info->Parameter1;
            nuint promoteFunction = info->Parameter2;
            switch (info->ScanProcedure)
            {
                case ScanProcedurePromote:
                    InternalCalls.RhpGCHeapCallPromoteFunction(promoteFunction, handle, context, 0);
                    break;

                case ScanProcedurePin:
                    InternalCalls.RhpGCHeapCallPromoteFunction(promoteFunction, handle, context, PromoteFlagPinned);
                    break;

                case ScanProcedureCheckPromoted:
                    if (InternalCalls.RhpGCHeapIsPromoted((byte*)*handle) == 0)
                    {
                        *handle = 0;
                    }

                    break;

                case ScanProcedurePromoteDependent:
                    Debug.Assert(userData is not null);
                    PromoteDependentHandle(handle, userData, context, promoteFunction);
                    break;

                case ScanProcedureClearDependent:
                    Debug.Assert(userData is not null);
                    if (InternalCalls.RhpGCHeapIsPromoted((byte*)*handle) == 0)
                    {
                        *handle = 0;
                        *userData = 0;
                    }
                    else
                    {
                        Debug.Assert(InternalCalls.RhpGCHeapIsPromoted((byte*)*userData) != 0);
                    }

                    break;

                case ScanProcedureUpdateDependent:
                    Debug.Assert(userData is not null);
                    InternalCalls.RhpGCHeapCallPromoteFunction(promoteFunction, handle, context, 0);
                    InternalCalls.RhpGCHeapCallPromoteFunction(promoteFunction, userData, context, 0);
                    break;

                case ScanProcedureUpdateWeakInterior:
                    Debug.Assert(userData is not null);
                    nuint oldPrimary = *handle;
                    InternalCalls.RhpGCHeapCallPromoteFunction(promoteFunction, handle, context, 0);
                    nuint newPrimary = *handle;
                    if (newPrimary != 0)
                    {
                        // The user data is the address of the interior pointer.
                        nuint* interior = *(nuint**)userData;
                        *interior = unchecked(*interior + (newPrimary - oldPrimary));
                    }

                    break;

                default:
                    InternalCalls.RhpGCHeapScanHandle(info->ScanProcedure, handle, userData, context, promoteFunction);
                    break;
            }
        }

        // Promotes the secondary object if the primary object is promoted. That can cause the promotion of the primary objects
        // of other handles, so this records whether another scan is necessary.
        private static unsafe void PromoteDependentHandle(nuint* handle, nuint* userData, nuint context, nuint promoteFunction)
        {
            nuint primary = ReadVolatile(handle);
            if (primary == 0)
            {
                return;
            }

            DependentHandleContext* dependentContext = InternalCalls.RhpGCHeapGetDependentHandleContext(context);
            if (InternalCalls.RhpGCHeapIsPromoted((byte*)primary) == 0)
            {
                dependentContext->HasUnpromotedPrimaries = 1;
            }
            else if (InternalCalls.RhpGCHeapIsPromoted((byte*)*userData) == 0)
            {
                InternalCalls.RhpGCHeapCallPromoteFunction(promoteFunction, userData, context, 0);
                dependentContext->HasPromoted = 1;
            }
        }

        private static unsafe void AgeHandleBlocks(byte* segment, uint block, uint count, uint ageMask)
        {
            uint* generations = (uint*)segment;
            for (uint i = block; i < block + count; i++)
            {
                uint ages = generations[i];
                generations[i] = AgeClumps(ages, ComputeClumpMask(ages, ageMask));
            }
        }

        // Sets a bit for each clump that is younger than the age mask.
        private static uint ComputeClumpMask(uint ages, uint ageMask) =>
            unchecked((ages & ClumpAgeClamp) - ageMask) & ClumpAgeMaskBits;

        private static uint AgeClumps(uint ages, uint clumpMask) => unchecked(ages + (clumpMask >> 6));

        private static unsafe int MinHandleAge(int minAge, nuint obj)
        {
            int age = InternalCalls.RhpGCHeapGetHandleAge((byte*)obj);
            return age < minAge ? age : minAge;
        }

        // The debug version of the handle table writes a special value to the handles that are destroyed.
        private static bool IsNullOrDestroyedHandle(nuint value) => value == 0 || value == DestroyedHandleValue;

        private static unsafe nuint* HandleBlockValues(byte* segment, uint block) =>
            (nuint*)(segment + HandleSegmentHeaderSize) + (nint)(block * HandlesPerBlock);

        private static unsafe nuint* HandleBlockUserData(byte* segment, uint block)
        {
            byte userDataBlock = segment[OffsetHandleUserData + (nint)block];
            Debug.Assert(userDataBlock != InvalidHandleBlock);
            return HandleBlockValues(segment, userDataBlock);
        }
    }
}
