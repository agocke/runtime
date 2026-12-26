// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Lays out and commits the tables that the GC keeps about the heap range: the card table, the brick table and so on,
    // see bookkeeping_element. They are reserved in one piece for the whole range, and committed as the used range grows.
    internal static partial class RuntimeExports
    {
        private const int MaxBookkeepingElements = 7;

        // Has to match bookkeeping_view in card_table.cpp.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct BookkeepingView
        {
            internal byte* LowestAddress;
            internal byte* HighestAddress;
            internal byte* Start;
            internal nuint* Layout;
            internal nuint* Sizes;
            internal byte** CoveredCommitted;
            internal nuint TableInfoSize;
            internal nuint PageSize;
            // The number of heap bytes that an entry of each table is for.
            internal nuint CardWordSpan;
            internal nuint BrickSpan;
            internal nuint CardBundleWordSpan;
            internal nuint RegionSpan;
            internal nuint MarkWordSpan;
            internal nuint SegMappingEntrySize;
            internal int WriteWatchShift;
            // Indices in bookkeeping_element, -1 for an element that doesn't exist in this build.
            internal int CardBundleElement;
            internal int WriteWatchElement;
            internal int RegionToGenerationElement;
            internal int SegMappingElement;
            internal int MarkArrayElement;
            internal int ElementCount;
            internal uint CardBundlesEnabled;
            internal uint ConcurrentEnabled;
        }

        private const int CardTableElement = 0;
        private const int BrickTableElement = 1;

        private static nuint AlignUpTo(nuint value, nuint alignment) => (value + (alignment - 1)) & ~(alignment - 1);

        private static nuint AlignDownTo(nuint value, nuint alignment) => value & ~(alignment - 1);

        private static unsafe void GetBookkeepingSizes(BookkeepingView* view, byte* start, byte* end, nuint* sizes)
        {
            nuint from = (nuint)start;
            nuint to = (nuint)end;
            nuint length = to - from;

            for (int i = 0; i < view->ElementCount; i++)
            {
                sizes[i] = 0;
            }

            sizes[CardTableElement] = ((to - 1) / view->CardWordSpan - from / view->CardWordSpan + 1) * sizeof(uint);

            Debug.Assert(AlignDownTo(from, view->BrickSpan) == from);
            Debug.Assert(AlignDownTo(to, view->BrickSpan) == to);
            sizes[BrickTableElement] = length / view->BrickSpan * sizeof(short);

            if (view->CardBundleElement >= 0 && view->CardBundlesEnabled != 0)
            {
                nuint span = view->CardBundleWordSpan;
                sizes[view->CardBundleElement] = (AlignUpTo(to, span) - AlignDownTo(from, span)) / span * sizeof(uint);
            }

            if (view->WriteWatchElement >= 0 && view->ConcurrentEnabled != 0)
            {
                nuint count = ((to - 1) >> view->WriteWatchShift) - (from >> view->WriteWatchShift) + 1;
                sizes[view->WriteWatchElement] = AlignUpTo(count, (nuint)sizeof(nuint));
            }

            sizes[view->RegionToGenerationElement] = length / view->RegionSpan;
            sizes[view->SegMappingElement] =
                (AlignUpTo(to, view->RegionSpan) - AlignDownTo(from, view->RegionSpan)) / view->RegionSpan *
                view->SegMappingEntrySize;

            if (view->MarkArrayElement >= 0 && view->ConcurrentEnabled != 0)
            {
                Debug.Assert(AlignDownTo(from, view->MarkWordSpan) == from);
                Debug.Assert(AlignDownTo(to, view->MarkWordSpan) == to);
                sizes[view->MarkArrayElement] = length / view->MarkWordSpan * sizeof(uint);
            }
        }

        private static unsafe nuint GetBookkeepingAlignment(BookkeepingView* view, int element)
        {
            if (element == BrickTableElement)
            {
                return sizeof(short);
            }

            if (element == view->WriteWatchElement || element == view->SegMappingElement)
            {
                return (nuint)sizeof(nuint);
            }

            if (element == view->RegionToGenerationElement)
            {
                return sizeof(byte);
            }

            // Pages of the mark array must not overlap with pages of the seg mapping table, because
            // commit_mark_array_by_range commits the mark array separately.
            if (element == view->MarkArrayElement)
            {
                return view->PageSize;
            }

            Debug.Assert(element == CardTableElement || element == view->CardBundleElement);
            return sizeof(uint);
        }

        // Gets the offset of each element, and as the last one the size of all of them.
        [RuntimeExport("RhpGCHeapGetBookkeepingLayout")]
        internal static unsafe void RhpGCHeapGetBookkeepingLayout(
            BookkeepingView* view, byte* start, byte* end, nuint* layout)
        {
            Debug.Assert(view->ElementCount <= MaxBookkeepingElements);
            nuint* sizes = stackalloc nuint[MaxBookkeepingElements];
            GetBookkeepingSizes(view, start, end, sizes);

            layout[CardTableElement] = AlignUpTo(view->TableInfoSize, GetBookkeepingAlignment(view, CardTableElement));
            for (int element = BrickTableElement; element <= view->ElementCount; element++)
            {
                layout[element] = layout[element - 1] + sizes[element - 1];
                if (element != view->ElementCount)
                {
                    layout[element] = AlignUpTo(layout[element], GetBookkeepingAlignment(view, element));
                }
            }
        }

        // Gets what has to be committed when the covered part of the heap range grows from one address to another.
        // newSizes are the logical sizes of the elements. commitSizes are the physical ones, which are whole pages.
        // Returns 0 if there is nothing to do.
        [RuntimeExport("RhpGCHeapGetBookkeepingCommitLayout")]
        internal static unsafe uint RhpGCHeapGetBookkeepingCommitLayout(
            BookkeepingView* view, byte* from, byte* to, byte** commitBegins, nuint* commitSizes, nuint* newSizes)
        {
            byte* start = view->LowestAddress;
            bool initialCommit = from == start;
            if (!initialCommit && to <= from)
            {
                return 0;
            }

            GetBookkeepingSizes(view, start, to, newSizes);

            // The mark array is committed separately.
            for (int i = CardTableElement; i <= view->SegMappingElement; i++)
            {
                nuint elementStart = (nuint)view->Start + view->Layout[i];
                nuint requiredBegin;
                nuint requiredEnd = elementStart + newSizes[i];
                nuint commitBegin;
                if (initialCommit)
                {
                    // The info in front of the card table is committed with it.
                    requiredBegin = (i == CardTableElement) ? (nuint)view->Start : elementStart;
                    commitBegin = AlignDownTo(requiredBegin, view->PageSize);
                }
                else
                {
                    // The page that the committed part ends in is committed already.
                    requiredBegin = elementStart + view->Sizes[i];
                    commitBegin = AlignUpTo(requiredBegin, view->PageSize);
                }

                Debug.Assert(requiredBegin <= requiredEnd);
                nuint commitEnd = AlignUpTo(requiredEnd, view->PageSize);

                // The next element commits the page that it starts in.
                nuint nextStart = AlignDownTo((nuint)view->Start + view->Layout[i + 1], view->PageSize);
                if (commitEnd > nextStart)
                {
                    commitEnd = nextStart;
                }

                if (commitBegin > commitEnd)
                {
                    commitBegin = commitEnd;
                }

                commitBegins[i] = (byte*)commitBegin;
                commitSizes[i] = commitEnd - commitBegin;
            }

            return 1;
        }

        // Commits all elements for the range, or none of them. Returns whether it did.
        [RuntimeExport("RhpGCHeapCommitBookkeeping")]
        internal static unsafe uint RhpGCHeapCommitBookkeeping(BookkeepingView* view, byte* from, byte* to)
        {
            byte** commitBegins = stackalloc byte*[MaxBookkeepingElements];
            nuint* commitSizes = stackalloc nuint[MaxBookkeepingElements];
            nuint* newSizes = stackalloc nuint[MaxBookkeepingElements];

            if (RhpGCHeapGetBookkeepingCommitLayout(view, from, to, commitBegins, commitSizes, newSizes) == 0)
            {
                return 1;
            }

            for (int i = CardTableElement; i <= view->SegMappingElement; i++)
            {
                if (commitSizes[i] == 0 ||
                    InternalCalls.RhpGCHeapCommitBookkeepingElement(commitBegins[i], commitSizes[i], i) != 0)
                {
                    continue;
                }

                for (int j = CardTableElement; j < i; j++)
                {
                    if (commitSizes[j] > 0)
                    {
                        InternalCalls.RhpGCHeapDecommitBookkeepingElement(commitBegins[j], commitSizes[j]);
                    }
                }

                return 0;
            }

            for (int i = CardTableElement; i < view->ElementCount; i++)
            {
                view->Sizes[i] = newSizes[i];
            }

            return 1;
        }

        // The used part of the heap range is about to grow. Returns 0 if the tables can't be committed for it.
        [RuntimeExport("RhpGCHeapGrowBookkeeping")]
        internal static unsafe uint RhpGCHeapGrowBookkeeping(BookkeepingView* view, byte* newUsed, uint minimalCommit)
        {
            byte* covered = *view->CoveredCommitted;
            Debug.Assert(newUsed > covered);

            if (minimalCommit == 0)
            {
                // Double what is covered so that this doesn't happen often.
                nuint committedSize = (nuint)(covered - view->LowestAddress);
                nuint totalSize = (nuint)(view->HighestAddress - view->LowestAddress);
                Debug.Assert(committedSize <= totalSize);
                nuint newCommittedSize = (committedSize * 2 < totalSize) ? committedSize * 2 : totalSize;
                byte* newCovered = view->LowestAddress + newCommittedSize;
                if (newCovered < newUsed)
                {
                    newCovered = newUsed;
                }

                if (RhpGCHeapCommitBookkeeping(view, covered, newCovered) != 0)
                {
                    *view->CoveredCommitted = newCovered;
                    return 1;
                }

                if (newCovered == newUsed)
                {
                    return 0;
                }
            }

            if (RhpGCHeapCommitBookkeeping(view, covered, newUsed) == 0)
            {
                return 0;
            }

            *view->CoveredCommitted = newUsed;
            return 1;
        }
    }
}
