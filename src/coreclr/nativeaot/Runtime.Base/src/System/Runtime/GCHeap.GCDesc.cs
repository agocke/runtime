// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.


using System.Runtime.CompilerServices;

using Internal.Runtime;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    internal unsafe struct GCDescSlotEnumerator
    {
        private byte** _nextSlot;
        private byte** _slotEnd;
        private byte* _nextSeries;
        private byte* _objectAddress;
        private byte* _startAddress;
        private byte* _repeatingSeriesEnd;
        private byte* _repeatingCursor;
        private nuint _objectSize;
        private nuint _repeatingSeriesCount;
        private nuint _repeatingSeriesIndex;
        private nuint _componentSize;
        private nint _ordinarySeriesRemaining;
        private bool _useStartAddress;
        private bool _isRepeating;

        internal byte** Current { get; private set; }

        // For repeating value-type arrays, repeatingSeriesEnd is the exclusive bound used by
        // go_through_object (objectAddress + objectSize - plug_skew).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Initialize(
            MethodTable* methodTable,
            byte* objectAddress,
            nuint objectSize,
            byte* startAddress,
            bool useStartAddress,
            byte* repeatingSeriesEnd)
        {
            _nextSlot = null;
            _slotEnd = null;
            _nextSeries = null;
            _objectAddress = objectAddress;
            _startAddress = startAddress;
            _repeatingSeriesEnd = repeatingSeriesEnd;
            _repeatingCursor = null;
            _objectSize = objectSize;
            _repeatingSeriesCount = 0;
            _repeatingSeriesIndex = 0;
            _componentSize = 0;
            _ordinarySeriesRemaining = 0;
            _useStartAddress = useStartAddress;
            _isRepeating = false;
            Current = null;

            Debug.Assert(methodTable is not null);
            Debug.Assert(objectAddress is not null);
            if (methodTable is null || objectAddress is null || !methodTable->ContainsGCPointers)
            {
                return;
            }

            // CGCDesc stores signed NumSeries immediately before the MethodTable.
            // Its series layout and repeating-array encoding are defined in gcdesc.h;
            // slot traversal follows go_through_object in gcinternal.h.
            nint seriesCount = *(nint*)((byte*)methodTable - sizeof(nuint));
            if (seriesCount == 0)
            {
                return;
            }

            byte* highestSeries = (byte*)methodTable - (3 * sizeof(nuint));
            _nextSeries = highestSeries;
            if (seriesCount > 0)
            {
                _ordinarySeriesRemaining = seriesCount;
                return;
            }

            nint minSeriesCount = unchecked((nint)(1UL << (sizeof(nint) * 8 - 1)));
            Debug.Assert(seriesCount != minSeriesCount);
            if (seriesCount == minSeriesCount)
            {
                return;
            }

            Debug.Assert(repeatingSeriesEnd != null);
            _isRepeating = true;
            _repeatingSeriesCount = (nuint)(-seriesCount);
            _componentSize = methodTable->ComponentSize;
            _repeatingCursor = (byte*)((nuint)objectAddress + *((nuint*)(highestSeries + sizeof(nuint))));

            Debug.Assert(_componentSize != 0);
            if (_componentSize == 0)
            {
                _isRepeating = false;
                return;
            }

            if (useStartAddress && startAddress > _repeatingCursor)
            {
                nuint distanceToStart = (nuint)startAddress - (nuint)_repeatingCursor;
                nuint componentsToSkip = distanceToStart / _componentSize;
                _repeatingCursor = (byte*)((nuint)_repeatingCursor + componentsToSkip * _componentSize);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool MoveNext()
        {
            while (true)
            {
                if (_nextSlot < _slotEnd)
                {
                    Current = _nextSlot++;
                    return true;
                }

                bool hasNext = _isRepeating ? TryPrepareNextRepeatingSeries() : TryPrepareNextOrdinarySeries();
                if (!hasNext)
                {
                    Current = null;
                    return false;
                }
            }
        }

        // Skips the slots before startAddress. Returns false if that exhausts the current series, in which
        // case Current is invalid until the next call to MoveNext.
        internal bool AdvanceTo(byte* startAddress)
        {
            Debug.Assert(_useStartAddress);
            _startAddress = startAddress;
            if ((byte*)_slotEnd <= startAddress)
            {
                _nextSlot = _slotEnd;
                return false;
            }

            if ((byte*)Current < startAddress)
            {
                Current = (byte**)startAddress;
                _nextSlot = Current + 1;
            }

            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool TryPrepareNextOrdinarySeries()
        {
            while (_ordinarySeriesRemaining > 0)
            {
                byte* series = _nextSeries;
                _nextSeries -= 2 * sizeof(nuint);
                _ordinarySeriesRemaining--;

                byte* firstSlot = (byte*)((nuint)_objectAddress + *((nuint*)(series + sizeof(nuint))));
                nuint seriesByteLength = unchecked(*(nuint*)series + _objectSize);
                byte* endSlot = (byte*)((nuint)firstSlot + seriesByteLength);

                if (_useStartAddress)
                {
                    if (endSlot <= _startAddress)
                    {
                        continue;
                    }

                    if (firstSlot < _startAddress)
                    {
                        firstSlot = _startAddress;
                    }
                }

                _nextSlot = (byte**)firstSlot;
                _slotEnd = (byte**)endSlot;
                if (_nextSlot < _slotEnd)
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryPrepareNextRepeatingSeries()
        {
            while (true)
            {
                if (_repeatingSeriesIndex == _repeatingSeriesCount)
                {
                    _repeatingSeriesIndex = 0;
                }

                if (_repeatingSeriesIndex == 0 && _repeatingCursor >= _repeatingSeriesEnd)
                {
                    return false;
                }

                nuint halfSizeTSize = (nuint)(sizeof(nuint) == sizeof(ulong) ? sizeof(uint) : sizeof(ushort));
                nuint itemOffset = _repeatingSeriesIndex * (2 * halfSizeTSize);
                byte* item = (byte*)((nuint)((byte*)_nextSeries) - itemOffset);
                nuint pointerCount = ReadHalfSizeT(item);
                nuint skipBytes = ReadHalfSizeT(item + halfSizeTSize);
                byte* firstSlot = _repeatingCursor;
                byte* endSlot = (byte*)((nuint)firstSlot + pointerCount * (nuint)sizeof(nuint));

                _repeatingCursor = (byte*)((nuint)endSlot + skipBytes);
                _repeatingSeriesIndex++;

                if (_useStartAddress)
                {
                    if (endSlot <= _startAddress)
                    {
                        continue;
                    }

                    if (firstSlot < _startAddress)
                    {
                        firstSlot = _startAddress;
                    }
                }

                _nextSlot = (byte**)firstSlot;
                _slotEnd = (byte**)endSlot;
                if (_nextSlot < _slotEnd)
                {
                    return true;
                }
            }
        }

        private static nuint ReadHalfSizeT(byte* address)
        {
            return sizeof(nuint) == sizeof(ulong) ? *(uint*)address : *(ushort*)address;
        }
    }
}
