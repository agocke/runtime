// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Threading;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Chooses the heaps that threads allocate on in a Server GC, see balance_heaps and balance_heaps_uoh.
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct BalanceHeapsView
        {
            internal byte** Heaps;
            // The offset in the heap of the dynamic data of the generation.
            internal nuint OffsetDynamicData;
            internal nuint OffsetAllocContextCount;
            // How much more space another heap needs to have for a thread to move to it.
            internal nuint Delta;
            internal int HeapCount;
            internal int OriginalHeap;
            internal int HomeHeap;
            // The heaps in the NUMA node of the home heap.
            internal int Start;
            internal int End;
            internal int AllocCount;
        }

        // Returns the number of the heap that a thread should allocate its small objects on. Other threads can change the
        // budgets and the counts while this runs, which is fine because this is just a heuristic.
        [RuntimeExport("RhpGCHeapSelectAllocHeap")]
        internal static unsafe int RhpGCHeapSelectAllocHeap(BalanceHeapsView* view)
        {
            int start = view->Start;
            int end = view->End;
            int finish = start + view->HeapCount;
            int original = view->OriginalHeap;
            int home = view->HomeHeap;
            nint originalSize = BalanceNewAllocation(view, original);
            nuint delta = view->Delta;
            int maxHeap;
            int originalContextCount;
            int maxContextCount;
            do
            {
                maxHeap = original;
                nint maxSize = unchecked(originalSize + (nint)delta);
                originalContextCount = AllocContextCount(view, original);
                maxContextCount = originalContextCount;
                if (original == home)
                {
                    maxSize = unchecked(maxSize + (nint)delta);
                }

                if (maxContextCount > 1)
                {
                    maxSize /= maxContextCount;
                }

                // Check if the new home heap has more space.
                if (original != home)
                {
                    // Favor the new home heap over the original heap.
                    nint size = unchecked(BalanceNewAllocation(view, home) + (nint)(delta * 2));
                    int contextCount = AllocContextCount(view, home);
                    if (contextCount > 0)
                    {
                        size /= contextCount + 1;
                    }

                    if (size > maxSize)
                    {
                        maxHeap = home;
                        maxSize = size;
                        maxContextCount = contextCount;
                    }
                }

                // Consider heaps both inside our local NUMA node, and outside, but with different thresholds.
                for (int pass = 0; pass < 2; pass++)
                {
                    // We will consider up to 4 consecutive (in a circular sense) other heaps from a semi random starting
                    // point. The allocation count often increases by multiples of 16 (due to the logic in balance_heaps),
                    // and we want to advance the starting point by 4 between successive calls, therefore the shift right by
                    // 2 bits.
                    int count = end - start;
                    int heap = start + ((view->AllocCount >> 2) + home) % count;
                    for (int tries = count < 4 ? count : 4; --tries >= 0; heap++)
                    {
                        // Wrap around if we hit the end of our range.
                        if (heap >= end)
                        {
                            heap -= count;
                        }

                        // Wrap around if we hit the end of the heap numbers.
                        while (heap >= view->HeapCount)
                        {
                            heap -= view->HeapCount;
                        }

                        // If the size is not bigger than what we already have, give up immediately, as it can't be a
                        // winner. This is a micro-optimization to avoid fetching the count and possibly dividing by it.
                        nint size = BalanceNewAllocation(view, heap);
                        if (size <= maxSize)
                        {
                            continue;
                        }

                        int contextCount = AllocContextCount(view, heap);
                        if (contextCount > 0)
                        {
                            size /= contextCount + 1;
                        }

                        if (size > maxSize)
                        {
                            maxHeap = heap;
                            maxSize = size;
                            maxContextCount = contextCount;
                        }
                    }

                    if (maxHeap != original || end >= finish)
                    {
                        // We already found a better heap, or there are no remote NUMA nodes.
                        break;
                    }

                    // Make it twice as hard to balance to remote nodes on NUMA. Like in the native code, this only has an
                    // effect if the outer loop runs again, because maxSize already includes the old delta.
                    start = end;
                    end = finish;
                    delta = view->Delta * 2;
                }
            }
            while (originalContextCount != AllocContextCount(view, original) ||
                maxContextCount != AllocContextCount(view, maxHeap));

            return maxHeap;
        }

        // balance_heaps_uoh. Returns the number of the heap that a large or pinned object should be allocated on.
        [RuntimeExport("RhpGCHeapSelectUohAllocHeap")]
        internal static unsafe int RhpGCHeapSelectUohAllocHeap(BalanceHeapsView* view)
        {
            int home = view->HomeHeap;
            int start = view->Start;
            int end = view->End;
            int finish = start + view->HeapCount;
            nint homeSize = BalanceNewAllocation(view, home);
            nuint minSize = BalanceDynamicData(view, home)->MinSize;
            nuint delta = minSize / 2;
            while (true)
            {
                int maxHeap = home;
                nint maxSize = unchecked(homeSize + (nint)delta);
                for (int i = start; i < end; i++)
                {
                    int heap = i % view->HeapCount;
                    nint size = BalanceNewAllocation(view, heap);
                    if (size > maxSize)
                    {
                        maxHeap = heap;
                        maxSize = size;
                    }
                }

                if (maxHeap != home || end >= finish)
                {
                    return maxHeap;
                }

                // Make it harder to balance to remote nodes on NUMA.
                start = end;
                end = finish;
                delta = minSize * 3 / 2;
            }
        }

        private static unsafe DynamicData* BalanceDynamicData(BalanceHeapsView* view, int heap)
        {
            Debug.Assert(heap >= 0);
            return (DynamicData*)(view->Heaps[heap] + (nint)view->OffsetDynamicData);
        }

        private static unsafe nint BalanceNewAllocation(BalanceHeapsView* view, int heap) =>
            Volatile.Read(ref BalanceDynamicData(view, heap)->NewAllocation);

        private static unsafe int AllocContextCount(BalanceHeapsView* view, int heap) =>
            Volatile.Read(ref *(int*)(view->Heaps[heap] + (nint)view->OffsetAllocContextCount));
    }
}
