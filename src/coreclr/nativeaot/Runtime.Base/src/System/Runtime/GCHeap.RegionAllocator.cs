// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Hands out the units that the reserved range is divided into, see region_allocator. The caller holds its lock.
    //
    // The map has an element for each unit. The first and the last element of a block hold the number of units in it, and
    // a bit that says whether it is free. Units between the left and the right used parts are free and not in a block.
    internal static partial class RuntimeExports
    {
        private const uint RegionFreeBit = 0x80000000;
        private const int AllocateForward = 1;
        private const int AllocateBackward = -1;

        // Has to match the start of region_allocator.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct RegionAllocator
        {
            internal byte* Start;
            internal byte* End;
            internal byte* LeftUsed;
            internal byte* RightUsed;
            internal uint TotalFreeUnits;
            internal nuint RegionAlignment;
            internal nuint LargeRegionAlignment;
            internal uint* MapLeftStart;
            internal uint* MapLeftEnd;
            internal uint* MapRightStart;
            internal uint* MapRightEnd;
            internal uint LeftUsedFreeUnits;
            internal uint RightUsedFreeUnits;
        }

        private static unsafe byte* RegionAddressOf(RegionAllocator* allocator, uint* mapIndex)
        {
            return allocator->Start + (nuint)(mapIndex - allocator->MapLeftStart) * allocator->RegionAlignment;
        }

        private static unsafe void MakeRegionBlock(uint* start, uint units, uint freeBit)
        {
            uint* end = start + (units - 1);
            *start = *end = freeBit | units;
        }

        private static unsafe byte* AllocateRegionAtEnd(RegionAllocator* allocator, uint units, int direction)
        {
            if (allocator->LeftUsed >= allocator->RightUsed)
            {
                return null;
            }

            nuint endRemaining = (nuint)(allocator->RightUsed - allocator->LeftUsed);
            if (endRemaining / allocator->RegionAlignment < units)
            {
                return null;
            }

            if (direction == AllocateForward)
            {
                MakeRegionBlock(allocator->MapLeftEnd, units, 0);
                allocator->MapLeftEnd += units;
                byte* address = allocator->LeftUsed;
                allocator->LeftUsed += units * allocator->RegionAlignment;
                return address;
            }

            Debug.Assert(direction == AllocateBackward);
            allocator->MapRightStart -= units;
            MakeRegionBlock(allocator->MapRightStart, units, 0);
            allocator->RightUsed -= units * allocator->RegionAlignment;
            return allocator->RightUsed;
        }

        // Returns null if there is no space. Sets atEnd if the used part of the range grew for this.
        [RuntimeExport("RhpGCHeapAllocateRegionUnits")]
        internal static unsafe byte* RhpGCHeapAllocateRegionUnits(
            RegionAllocator* allocator, uint units, int direction, uint* atEnd)
        {
            Debug.Assert(direction == AllocateForward || direction == AllocateBackward);
            *atEnd = 0;
            bool forward = direction == AllocateForward;
            uint* current = forward ? allocator->MapLeftStart : allocator->MapRightEnd;
            uint* end = forward ? allocator->MapLeftEnd : allocator->MapRightStart;
            uint* usedFreeUnits = forward ? &allocator->LeftUsedFreeUnits : &allocator->RightUsedFreeUnits;

            if (*usedFreeUnits >= units)
            {
                while (forward ? current < end : current > end)
                {
                    uint value = forward ? *current : *(current - 1);
                    uint currentUnits = value & ~RegionFreeBit;
                    if ((value & RegionFreeBit) != 0 && currentUnits >= units)
                    {
                        *usedFreeUnits -= units;

                        // Use the part of the free block that is nearest to where the search started.
                        uint* busyBlock = forward ? current : current - units;
                        uint* freeBlock = forward ? current + units : current - currentUnits;
                        MakeRegionBlock(busyBlock, units, 0);
                        if (currentUnits > units)
                        {
                            MakeRegionBlock(freeBlock, currentUnits - units, RegionFreeBit);
                        }

                        allocator->TotalFreeUnits -= units;
                        return RegionAddressOf(allocator, busyBlock);
                    }

                    if (forward)
                    {
                        current += currentUnits;
                    }
                    else
                    {
                        current -= currentUnits;
                    }
                }
            }

            byte* address = AllocateRegionAtEnd(allocator, units, direction);
            if (address is not null)
            {
                allocator->TotalFreeUnits -= units;
                *atEnd = 1;
            }

            return address;
        }

        // Frees the block of a region and merges it with its free neighbors.
        [RuntimeExport("RhpGCHeapDeleteRegionUnits")]
        internal static unsafe void RhpGCHeapDeleteRegionUnits(RegionAllocator* allocator, byte* regionStart)
        {
            Debug.Assert(((nuint)regionStart & (allocator->RegionAlignment - 1)) == 0);

            uint* current = allocator->MapLeftStart + (nuint)(regionStart - allocator->Start) / allocator->RegionAlignment;
            uint units = *current;
            Debug.Assert((units & RegionFreeBit) == 0);

            uint* regionEndIndex = current + units;
            byte* regionEnd = RegionAddressOf(allocator, regionEndIndex);
            uint freeUnits = units;
            uint* free = current;

            if (free <= allocator->MapLeftEnd)
            {
                allocator->LeftUsedFreeUnits += freeUnits;
            }
            else
            {
                Debug.Assert(free >= allocator->MapRightStart);
                allocator->RightUsedFreeUnits += freeUnits;
            }

            if (current != allocator->MapLeftStart && current != allocator->MapRightStart)
            {
                uint previous = *(current - 1);
                if ((previous & RegionFreeBit) != 0)
                {
                    uint previousUnits = previous & ~RegionFreeBit;
                    free -= previousUnits;
                    freeUnits += previousUnits;
                }
            }

            // A free block never touches the unused part in the middle, so there is no need to move the end of the region
            // when the block after it is free.
            if (regionEnd != allocator->LeftUsed && regionEnd != allocator->End)
            {
                uint next = *regionEndIndex;
                if ((next & RegionFreeBit) != 0)
                {
                    freeUnits += next & ~RegionFreeBit;
                }
            }

            if (regionEnd == allocator->LeftUsed)
            {
                allocator->LeftUsedFreeUnits -= freeUnits;
                allocator->MapLeftEnd = free;
                allocator->LeftUsed = RegionAddressOf(allocator, free);
            }
            else if (regionStart == allocator->RightUsed)
            {
                allocator->RightUsedFreeUnits -= freeUnits;
                allocator->MapRightStart = free + freeUnits;
                allocator->RightUsed = RegionAddressOf(allocator, free + freeUnits);
            }
            else
            {
                MakeRegionBlock(free, freeUnits, RegionFreeBit);
            }

            allocator->TotalFreeUnits += units;
        }

        // Moves the free regions with the highest addresses to other lists, until these have the given number of units more.
        [RuntimeExport("RhpGCHeapMoveHighestFreeRegions")]
        internal static unsafe void RhpGCHeapMoveHighestFreeRegions(
            RegionAllocator* allocator, RegionLayout* layout, long units, uint smallRegions, RegionFreeList* toLists)
        {
            Debug.Assert(units > 0);

            uint* current = allocator->MapLeftEnd - 1;
            uint* lowest = allocator->MapLeftStart;
            while (current >= lowest)
            {
                uint value = *current;
                uint currentUnits = value & ~RegionFreeBit;
                if ((value & RegionFreeBit) == 0 && (currentUnits == 1) == (smallRegions != 0))
                {
                    byte* address = RegionAddressOf(allocator, current - (currentUnits - 1));
                    HeapSegmentPrefix* region = (HeapSegmentPrefix*)(layout->SegmentMappingTable +
                        ((nuint)address >> layout->SegmentShift) * layout->SegmentMappingEntrySize);
                    if (region->Allocated is null)
                    {
                        RegionFreeList* toList = &toLists[RhpGCHeapRegionKind(layout, region)];
                        if (*ContainingList(layout, region) != toList)
                        {
                            if (units < currentUnits)
                            {
                                break;
                            }

                            units -= currentUnits;
                            RhpGCHeapUnlinkFreeRegion(layout, region);
                            RhpGCHeapAddRegionFront(layout, toList, region);
                        }
                    }
                }

                current -= currentUnits;
            }
        }
    }
}
