// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Internal.Runtime;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Marking through the objects on the pages that the mutators wrote to while the background GC was marking,
    // corresponding to revisit_written_pages in background.cpp. See GCHeap.BackgroundMark.cs for what has to be
    // observed because of foreground GCs. While the mutators are running only gen2 and the UOH generations are
    // visited, and foreground GCs don't move the objects in those.
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct BackgroundRevisitView
        {
            internal BackgroundMarkView* Mark;
            internal ExclusiveSyncView* AllocLock;
            // Growing the card table replaces the brick table, which can happen during a foreground GC.
            internal short** BrickTable;
            internal byte** LowestAddress;
            internal byte** WrittenAddresses;
            internal nuint MaxWrittenAddresses;
            internal HeapSegmentPrefix* EphemeralRegion;
            internal byte** AllocAllocated;
            internal nuint WriteWatchUnitSize;
            internal nuint PageSize;
            internal nuint DirtiedPages;
            internal nuint MarkedObjects;
            internal int AlignmentConstant;
            internal int Concurrent;
            internal int ResetOnly;
            internal int Uoh;
        }

        // The part of revisit_written_pages that handles one generation. Resetting only is for the parts of regions
        // outside of the range of the background GC, which are considered live.
        [RuntimeExport("RhpGCHeapBackgroundRevisitWrittenPages")]
        internal static unsafe void RhpGCHeapBackgroundRevisitWrittenPages(
            BackgroundRevisitView* view,
            HeapSegmentPrefix* firstRegion)
        {
            BackgroundMarkView* mark = view->Mark;
            bool resetOnly = view->ResetOnly != 0;
            HeapSegmentPrefix* region = HeapSegmentReadWrite(firstRegion);
            Debug.Assert(region is not null);
            for (; region is not null; region = HeapSegmentNextReadWrite(region))
            {
                if (resetOnly &&
                    (region->Mem >= mark->SavedLowestAddress || region->Reserved <= mark->SavedHighestAddress))
                {
                    continue;
                }

                byte* baseAddress = region->Mem;
                if (resetOnly && baseAddress < mark->SavedLowestAddress)
                {
                    baseAddress = mark->SavedLowestAddress;
                }

                nuint count = view->MaxWrittenAddresses;
                byte* lastPage = null;
                byte* lastObject = region->Mem;
                while (true)
                {
                    byte* highAddress = region->Allocated;
                    if (resetOnly)
                    {
                        if (region == view->EphemeralRegion)
                        {
                            highAddress = *view->AllocAllocated;
                        }

                        highAddress = Min(highAddress, mark->SavedHighestAddress);
                    }

                    if (baseAddress >= highAddress || count < view->MaxWrittenAddresses)
                    {
                        break;
                    }

                    // This takes the GC lock while the mutators are running, so a foreground GC can happen here.
                    count = InternalCalls.RhpGCHeapBackgroundGetWrittenPages(
                        mark->Heap, baseAddress, (nuint)(highAddress - baseAddress), view->Concurrent);
                    view->DirtiedPages += count;

                    if (!resetOnly)
                    {
                        // There can be new objects after the previous end of the region now.
                        highAddress = region->Allocated;
                        for (nuint i = 0; i < count; i++)
                        {
                            byte* page = view->WrittenAddresses[i];
                            Debug.Assert(page < highAddress);
                            if (page < highAddress)
                            {
                                RevisitWrittenPage(view, page, highAddress, ref lastPage, ref lastObject);
                            }
                        }
                    }

                    if (count >= view->MaxWrittenAddresses)
                    {
                        baseAddress = view->WrittenAddresses[view->MaxWrittenAddresses - 1] + (nint)view->WriteWatchUnitSize;
                        count = view->MaxWrittenAddresses;
                    }
                }
            }
        }

        // revisit_written_page
        private static unsafe void RevisitWrittenPage(
            BackgroundRevisitView* view,
            byte* page,
            byte* highAddress,
            ref byte* lastPage,
            ref byte* lastObject)
        {
            BackgroundMarkView* mark = view->Mark;
            bool concurrent = view->Concurrent != 0;
            bool useAllocLock = concurrent && view->Uoh != 0;

            byte* objectAddress;
            if (view->Uoh != 0 || lastPage + (nint)view->WriteWatchUnitSize == page || page <= lastObject)
            {
                objectAddress = lastObject;
            }
            else
            {
                RelocateSurvivorsView bricks = default;
                bricks.BrickTable = *view->BrickTable;
                bricks.LowestAddress = *view->LowestAddress;
                objectAddress = FindFirstObject(&bricks, page, lastObject);
                // The same object can be visited again, but for a different page.
                Debug.Assert(objectAddress >= lastObject);
            }

            byte* limit = Min(highAddress, page + (nint)view->WriteWatchUnitSize);
            bool done = false;
            while (!done && objectAddress < limit)
            {
                nuint size;
                if (useAllocLock)
                {
                    BgcMarkSet(view->AllocLock, objectAddress);
                    size = GetUohObjectSize(mark, objectAddress);
                }
                else
                {
                    size = GetObjectSize(objectAddress);
                }

                byte* nextObject = objectAddress + (nint)AlignObjectSize(size, (nuint)view->AlignmentConstant);
                Debug.Assert(nextObject > objectAddress);
                if (nextObject >= page)
                {
                    if (mark->MultipleHeaps != 0 && concurrent)
                    {
                        // Another background GC thread can mark an object that this one found unmarked, and go
                        // through its references. When the mutators write to more of its pages after that, those
                        // have to be revisited, so this can't skip past the object.
                        lastObject = objectAddress;
                    }

                    if (ContainsGCPointers(objectAddress) && BackgroundObjectMarked(mark, objectAddress))
                    {
                        GCDescSlotEnumerator slots = default;
                        slots.Initialize(
                            GetMethodTable(objectAddress),
                            objectAddress,
                            size,
                            page,
                            useStartAddress: true,
                            objectAddress + (nint)size - sizeof(nuint));
                        while (slots.MoveNext())
                        {
                            if ((byte*)slots.Current >= limit)
                            {
                                done = true;
                                break;
                            }

                            view->MarkedObjects++;
                            BackgroundMarkObject(mark, *slots.Current);
                        }
                    }
                    else if (concurrent && IsFreeObject(mark, objectAddress) && nextObject > limit)
                    {
                        // This can be an object that is being allocated, which looks like a free object until its
                        // memory is cleared. By the next time the written pages are determined it can be a valid
                        // object with changes on more pages, so it can't be skipped yet.
                        //
                        // The same is the case for a free object into which a foreground GC allocates while this
                        // is waiting for the GC lock to determine the written pages.
                        done = true;
                    }
                }

                if (useAllocLock)
                {
                    BgcMarkDone(view->AllocLock);
                }

                if (!done)
                {
                    objectAddress = nextObject;
                }
            }

            if (mark->MultipleHeaps != 0 && concurrent)
            {
                Debug.Assert(lastObject < limit);
            }
            else
            {
                lastObject = objectAddress;
            }

            lastPage = (byte*)((nuint)objectAddress & ~(view->PageSize - 1));

            if (concurrent)
            {
                AllowForegroundGC(mark);
            }
        }
    }
}
