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
        private const nuint DestroyedHandleValue = 7;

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
            internal void* ScanProcedure;
            internal nuint Parameter1;
            internal nuint Parameter2;
            internal uint AgeMask;
            internal uint BlocksScanned;
            internal uint BlocksScannedNonTrivially;
            internal uint HandleSlotsScanned;
            internal uint HandlesActuallyScanned;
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

        [RuntimeExport("RhpGCHeapAgeHandleBlocks")]
        internal static unsafe void RhpGCHeapAgeHandleBlocks(byte* segment, uint block, uint count, HandleScanInfo* info) =>
            AgeHandleBlocks(segment, block, count, FullGcAgeMask);

        [RuntimeExport("RhpGCHeapAgeHandleBlocksEphemeral")]
        internal static unsafe void RhpGCHeapAgeHandleBlocksEphemeral(
            byte* segment, uint block, uint count, HandleScanInfo* info) =>
            AgeHandleBlocks(segment, block, count, info->AgeMask);

        [RuntimeExport("RhpGCHeapScanHandleBlocks")]
        internal static unsafe void RhpGCHeapScanHandleBlocks(byte* segment, uint block, uint count, HandleScanInfo* info)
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
        [RuntimeExport("RhpGCHeapScanHandleBlocksEphemeral")]
        internal static unsafe void RhpGCHeapScanHandleBlocksEphemeral(
            byte* segment, uint block, uint count, HandleScanInfo* info)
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
        [RuntimeExport("RhpGCHeapResetHandleBlockAges")]
        internal static unsafe void RhpGCHeapResetHandleBlockAges(byte* segment, uint block, uint count, HandleScanInfo* info)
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
                InternalCalls.RhpGCHeapScanHandle(
                    info->ScanProcedure, &values[i], userData is null ? null : &userData[i], info->Parameter1, info->Parameter2);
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
