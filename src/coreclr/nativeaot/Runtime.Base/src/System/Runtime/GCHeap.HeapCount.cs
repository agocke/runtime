// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Decides how many heaps Server GC should use and how large the gen0 budget may be, based on samples of recent GCs.
    // The throughput cost percentage (tcp) of a sample is the part of the time that went into the GC and into waiting for
    // the more space locks. See dynamic_heap_count_data_t.
    internal static partial class RuntimeExports
    {
        private const int HeapCountSampleSize = 3;
        private const int RecordedAdjustmentSize = 4;
        private const int RecordedTcpArraySize = 64;

        // adjust_metric
        private const int NotAdjusted = 0;
        private const int AdjustBudget = 1;
        private const int AdjustHeapCount = 2;

        // decide_change_condition
        private const int ChangeTooFewSamples = 0x2;
        private const int ChangeNotEnoughDiffAccumulated = 0x4;
        private const int ChangeAlreadyTowardTarget = 0x8;
        private const int ChangeTcpInRange = 0x10;
        private const int ChangeTemporary = 0x20;

        // hc_change_freq_reason
        private const int FrequencyExpensiveChange = 0x1;
        private const int FrequencyDecrease = 0x2;
        private const int FrequencyMultipleDecreases = 0x4;
        private const int FrequencyFluctuation = 0x8;

        // decide_adjustment_reason
        private const int AdjustmentLimitedByBounds = 0x1;
        private const int AdjustmentCannotAdjustBudget = 0x2;
        private const int AdjustmentChangeTooSmall = 0x4;
        private const int AdjustmentChangeTooSoon = 0x8;

        [StructLayout(LayoutKind.Sequential)]
        internal struct HeapCountSample
        {
            internal ulong ElapsedBetweenGcs;
            internal ulong GcPauseTime;
            internal ulong MslWaitTime;
            internal nuint GcIndex;
            internal nuint GcSurvivedSize;
            internal int Gen0BudgetPerHeap;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct HeapCountAdjustment
        {
            internal int Metric;
            internal int Count;
            internal int AverageMslPerHeap;
            internal float Distance;
            internal int HeapCountChange;
            internal nuint GcIndex;
            internal byte Successful;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct HeapCountGen2Sample
        {
            internal nuint GcIndex;
            internal ulong GcDuration;
            internal float GcPercent;
        }

        // Has to match dynamic_heap_count_data_t.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct HeapCountData
        {
            internal float TargetTcp;
            internal float TargetGen2Tcp;
            internal float Gen0GrowthRatioPercent;
            internal float Gen0GrowthRatioMin;
            internal float Gen0GrowthRatioMax;
            internal uint SampleIndex;
            internal HeapCountSample Sample0;
            internal HeapCountSample Sample1;
            internal HeapCountSample Sample2;
            internal nint MetricName0;
            internal nint MetricName1;
            internal nint MetricName2;
            internal nint MetricName3;
            internal HeapCountAdjustment Adjustment0;
            internal HeapCountAdjustment Adjustment1;
            internal HeapCountAdjustment Adjustment2;
            internal HeapCountAdjustment Adjustment3;
            internal int CurrentAdjustmentIndex;
            internal nuint CurrentSamplesCount;
            internal nuint ProcessedSamplesCount;
            internal fixed float RecordedTcpRearranged[RecordedTcpArraySize];
            internal fixed float RecordedTcp[RecordedTcpArraySize];
            internal int RecordedTcpIndex;
            internal int TotalRecordedTcp;
            internal int TcpCountInRearrange;
            internal float TcpSlopeInRearrange;
            internal float AroundTargetAccumulation;
            internal float AroundTargetThreshold;
            internal nuint MaxGen0NewAllocation;
            internal nuint MinGen0NewAllocation;
            internal uint Gen2SampleIndex;
            internal HeapCountGen2Sample Gen2Sample0;
            internal HeapCountGen2Sample Gen2Sample1;
            internal HeapCountGen2Sample Gen2Sample2;
            internal nuint CurrentGen2SamplesCount;
            internal nuint ProcessedGen2SamplesCount;
            internal nuint Gen2LastChangedSampleCount;
            internal int NewHeapCount;
            internal int LastHeapCount;
            internal int IdleThreadCount;
            internal int IdleBgcThreadCount;
            internal byte InitOnly;
            internal byte ShouldChangeHeapCount;
            internal int HeapCountToChangeTo;
        }

        // Has to match heap_count_view in dynamic_heap_count.cpp.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct HeapCountView
        {
            internal HeapCountData* Data;
            internal byte* TriggerInitialGen2;
            internal ulong ChangeHeapCountTime;
            internal nuint CurrentGcIndex;
            internal nuint LastBgcIndex;
            internal nuint TotalSohStableSize;
            internal nuint AlignmentMask;
            internal int HeapCount;
            internal int MaxHeapCount;
            internal int ConserveMemory;
            internal uint BgcInProgress;
        }

        // What was decided and why, for the events. Has to match heap_count_decision in dynamic_heap_count.cpp.
        [StructLayout(LayoutKind.Sequential)]
        internal struct HeapCountDecision
        {
            internal nuint StableSize;
            internal nuint GcsSinceLastChange;
            internal nuint Gen2sSinceLastChange;
            internal uint ProcessedSamples;
            internal uint ProcessedGen2Samples;
            internal int NewHeapCount;
            internal int MaxHeapCountForBudget;
            internal int MinHeapCountForBudget;
            internal float MedianTcp;
            internal float TcpToConsider;
            internal float AroundTargetAccumulation;
            internal int RecordedTcpCount;
            internal float RecordedTcpSlope;
            internal int AggressivenessFactor;
            internal int ChangeDecision;
            internal int AdjustmentReason;
            internal int ChangeFrequencyFactor;
            internal int ChangeFrequencyReason;
            internal int AdjustedMetric;
            internal float MedianGen2Tcp;
        }

        private static float MedianOfThree(float a, float b, float c)
        {
            if (a > b)
            {
                float t = a;
                a = b;
                b = t;
            }

            if (b > c)
            {
                b = c;
            }

            return (a > b) ? a : b;
        }

        // Like round in C: halfway cases go away from zero.
        private static int RoundToInt(double value)
        {
            double truncated = (double)(long)value;
            double rest = value - truncated;
            if (rest >= 0.5)
            {
                truncated += 1;
            }
            else if (rest <= -0.5)
            {
                truncated -= 1;
            }

            return (int)truncated;
        }

        private static unsafe HeapCountAdjustment* GetHeapCountAdjustment(HeapCountData* data, int distanceToCurrent)
        {
            int index = (data->CurrentAdjustmentIndex + RecordedAdjustmentSize + distanceToCurrent) % RecordedAdjustmentSize;
            return &data->Adjustment0 + index;
        }

        private static unsafe void RecordHeapCountAdjustment(
            HeapCountData* data, int metric, float distance, int change, nuint gcIndex)
        {
            HeapCountAdjustment* adjustment;
            if (metric == AdjustBudget)
            {
                // There can be many in a row, so these are only counted.
                adjustment = GetHeapCountAdjustment(data, -1);
                if (adjustment->Metric == AdjustBudget)
                {
                    adjustment->Count++;
                    return;
                }
            }

            adjustment = &data->Adjustment0 + data->CurrentAdjustmentIndex;
            adjustment->Metric = metric;
            adjustment->Count = 1;
            adjustment->Distance = distance;
            adjustment->HeapCountChange = change;
            adjustment->GcIndex = gcIndex;
            data->CurrentAdjustmentIndex = (data->CurrentAdjustmentIndex + 1) % RecordedAdjustmentSize;
        }

        // Adjusting the budget is only recorded to detect that the heap count should change instead. So forget it when that
        // happens.
        private static unsafe void ResetBudgetAdjustment(HeapCountData* data)
        {
            HeapCountAdjustment* adjustment = GetHeapCountAdjustment(data, -1);
            if (adjustment->Metric == AdjustBudget)
            {
                *adjustment = default;
                data->CurrentAdjustmentIndex =
                    (data->CurrentAdjustmentIndex + RecordedAdjustmentSize - 1) % RecordedAdjustmentSize;
            }
        }

        private static unsafe float GetAverageRearrangedTcp(HeapCountData* data, int startIndex, int endIndex)
        {
            float total = 0;
            for (int i = startIndex; i >= endIndex; i--)
            {
                Debug.Assert(i > 0 && i < data->TcpCountInRearrange);
                total += data->RecordedTcpRearranged[i];
            }

            return total / (startIndex - endIndex + 1);
        }

        // If there are many entries, the tcp has been stable for a while. If it then changes dramatically, this is treated
        // as temporary. Sets tcpToConsider to the average of the last entries, or to the last one.
        private static unsafe bool IsTemporaryTcpChange(HeapCountData* data, float* tcpToConsider)
        {
            const int AverageCount = 3;
            int count = data->TcpCountInRearrange;
            Debug.Assert(count >= 1);
            int startIndex = count - 1;

            // With few entries or a really steep slope the tcp is far from the target.
            float slope = data->TcpSlopeInRearrange;
            if (count <= AverageCount || slope > 3.0f || slope < -3.0f)
            {
                *tcpToConsider = data->RecordedTcpRearranged[startIndex];
                return false;
            }

            int endIndex = startIndex - AverageCount + 1;
            float average = GetAverageRearrangedTcp(data, startIndex, endIndex);
            *tcpToConsider = average;
            if (count <= AverageCount * 3)
            {
                return false;
            }

            // Are the entries before those within 30% of this average?
            startIndex = endIndex - 1;
            endIndex = startIndex - AverageCount + 1;
            float lastAverage = GetAverageRearrangedTcp(data, startIndex, endIndex);
            float difference = (average > lastAverage) ?
                (average - lastAverage) / lastAverage :
                (lastAverage - average) / average;
            return (double)difference > 0.3;
        }

        private static unsafe void AddRecordedTcp(HeapCountData* data, float tcp)
        {
            data->TotalRecordedTcp++;
            data->RecordedTcp[data->RecordedTcpIndex] = tcp;
            data->RecordedTcpIndex++;
            if (data->RecordedTcpIndex == RecordedTcpArraySize)
            {
                data->RecordedTcpIndex = 0;
            }
        }

        // Copies the entries of the circular buffer from oldest to newest. Returns the number of them.
        private static unsafe int RearrangeRecordedTcp(HeapCountData* data)
        {
            int copied = 0;
            if (data->TotalRecordedTcp >= RecordedTcpArraySize)
            {
                for (int i = data->RecordedTcpIndex; i < RecordedTcpArraySize; i++)
                {
                    data->RecordedTcpRearranged[copied++] = data->RecordedTcp[i];
                }
            }

            for (int i = 0; i < data->RecordedTcpIndex; i++)
            {
                data->RecordedTcpRearranged[copied++] = data->RecordedTcp[i];
            }

            return copied;
        }

        private static unsafe float GetTcpSlope(float* values, int count)
        {
            Debug.Assert(count > 0);
            if (count == 1)
            {
                return 0;
            }

            int indexSum = 0;
            float valueSum = 0;
            for (int i = 0; i < count; i++)
            {
                indexSum += i;
                valueSum += values[i];
            }

            float averageIndex = (float)indexSum / count;
            float averageValue = valueSum / count;
            float numerator = 0;
            float denominator = 0;
            for (int i = 0; i < count; i++)
            {
                numerator += ((float)i - averageIndex) * (values[i] - averageValue);
                denominator += ((float)i - averageIndex) * ((float)i - averageIndex);
            }

            return numerator / denominator;
        }

        private static unsafe void ResetTcpAccumulation(HeapCountData* data)
        {
            data->AroundTargetAccumulation = 0;
            data->TotalRecordedTcp = 0;
            data->RecordedTcpIndex = 0;
        }

        // If the last adjustment was in the same direction and worked, and the target still isn't reached, do more.
        private static unsafe int GetHeapCountAggressiveness(HeapCountData* data, int change)
        {
            HeapCountAdjustment* adjustment = GetHeapCountAdjustment(data, -1);
            bool succeeded = adjustment->Metric == AdjustHeapCount &&
                (change > 0) == (adjustment->HeapCountChange > 0) &&
                adjustment->Successful != 0;
            return succeeded ? 2 : 1;
        }

        private static unsafe void CheckSuccessAfterAdjustment(
            HeapCountData* data, nuint gcIndex, HeapCountAdjustment* adjustment, float tcp)
        {
            nuint changedIndex = adjustment->GcIndex;
            if (changedIndex == 0 || gcIndex >= changedIndex + 2 * HeapCountSampleSize)
            {
                return;
            }

            if (adjustment->Metric == AdjustHeapCount)
            {
                // Only checks that the tcp changed in the right direction.
                bool adjustedUp = adjustment->HeapCountChange > 0;
                bool tcpReduced = tcp < adjustment->Distance + data->TargetTcp;
                adjustment->Successful = (adjustedUp == tcpReduced) ? (byte)1 : (byte)0;
            }
        }

        private static unsafe bool ShouldConsiderHeapCountChange(
            HeapCountView* view, float tcp, HeapCountDecision* decision)
        {
            HeapCountData* data = view->Data;
            nuint gcIndex = view->CurrentGcIndex;
            HeapCountAdjustment* adjustment = GetHeapCountAdjustment(data, -1);
            nuint changedIndex = adjustment->GcIndex;

            CheckSuccessAfterAdjustment(data, gcIndex, adjustment, tcp);

            float difference = tcp - data->TargetTcp;
            data->AroundTargetAccumulation += difference;
            float accumulation = data->AroundTargetAccumulation;
            decision->AroundTargetAccumulation = accumulation;

            decision->GcsSinceLastChange = gcIndex - changedIndex;
            if (changedIndex != 0 && gcIndex - changedIndex < 2 * HeapCountSampleSize)
            {
                decision->ChangeDecision = ChangeTooFewSamples;
                return false;
            }

            if (accumulation < data->AroundTargetThreshold && accumulation > -data->AroundTargetThreshold)
            {
                decision->ChangeDecision = ChangeNotEnoughDiffAccumulated;
                return false;
            }

            int count = RearrangeRecordedTcp(data);
            decision->RecordedTcpCount = count;
            float slope = GetTcpSlope(data->RecordedTcpRearranged, count);
            decision->RecordedTcpSlope = slope;

            // Is it clearly going in the right direction already?
            // If the threshold is 2 * target, this means that the average tcp in the buffer is 40% higher or lower.
            if (count >= 5 &&
                ((accumulation > 0 && (double)slope < -0.2) || (accumulation < 0 && (double)slope > 0.2)))
            {
                decision->ChangeDecision = ChangeAlreadyTowardTarget;
                ResetTcpAccumulation(data);
                return false;
            }

            double relativeDifference = (double)(difference / data->TargetTcp);
            if (relativeDifference <= 0.2 && relativeDifference >= -0.2 && (double)slope <= 0.1 && (double)slope >= -0.1)
            {
                decision->ChangeDecision = ChangeTcpInRange;
                ResetTcpAccumulation(data);
                return false;
            }

            data->TcpCountInRearrange = count;
            data->TcpSlopeInRearrange = slope;
            if (IsTemporaryTcpChange(data, &decision->TcpToConsider))
            {
                decision->ChangeDecision = ChangeTemporary;
                ResetTcpAccumulation(data);
                return false;
            }

            return true;
        }

        // How much the heap count may grow at once: 4 for 1 heap, 7 for 8 heaps, 9 for 16 heaps, 14 for 64 heaps.
        private static int GetMaxHeapCountGrowth(int heapCount)
        {
            return RoundToInt(heapCount * (4.0 * InternalCalls.pow(heapCount, -0.7)));
        }

        // Gets how many times the number of samples has to pass between changes of the heap count.
        private static unsafe int GetHeapCountChangeFrequencyFactor(
            HeapCountView* view, int change, nuint changedIndex, HeapCountDecision* decision)
        {
            const int IncreaseFactor = 3;
            HeapCountData* data = view->Data;
            int factor = IncreaseFactor;
            decision->ChangeFrequencyReason = 0;

            if (changedIndex != 0)
            {
                if (view->ChangeHeapCountTime == 0)
                {
                    return 0;
                }

                // If changing the heap count is expensive, do it less often.
                ulong totalPauseTime = 0;
                for (int i = 0; i < HeapCountSampleSize; i++)
                {
                    totalPauseTime += (&data->Sample0 + i)->GcPauseTime;
                }

                ulong averagePauseTime = totalPauseTime / HeapCountSampleSize;
                if (view->ChangeHeapCountTime > averagePauseTime)
                {
                    factor *= 2 * (int)(view->ChangeHeapCountTime / averagePauseTime);
                    decision->ChangeFrequencyReason = FrequencyExpensiveChange;
                }
            }

            if (change < 0)
            {
                // Decrease less often than increase.
                factor *= 2;
                decision->ChangeFrequencyReason |= FrequencyDecrease;

                if (GetHeapCountAdjustment(data, -1)->HeapCountChange < 0)
                {
                    factor *= 2;
                    decision->ChangeFrequencyReason |= FrequencyMultipleDecreases;
                }
                else
                {
                    // Was there a decrease shortly before the last increase?
                    HeapCountAdjustment* adjustment = GetHeapCountAdjustment(data, -2);
                    if (adjustment->GcIndex > 0 &&
                        adjustment->HeapCountChange < 0 &&
                        changedIndex - adjustment->GcIndex < IncreaseFactor * 2 * HeapCountSampleSize)
                    {
                        factor *= 4;
                        decision->ChangeFrequencyReason |= FrequencyFluctuation;
                    }
                }
            }

            return factor;
        }

        // Decides whether to change the heap count, or the budget, or nothing. Limits the change to what is possible.
        private static unsafe int DecideHeapCountMetric(
            HeapCountView* view, int maxGrowth, int* change, HeapCountDecision* decision)
        {
            HeapCountData* data = view->Data;
            int heapCount = view->HeapCount;
            int limitedChange = *change;
            if (limitedChange > 0)
            {
                limitedChange = (maxGrowth < limitedChange) ? maxGrowth : limitedChange;
            }
            else if (limitedChange < 0 && limitedChange + heapCount < 1)
            {
                limitedChange = 1 - heapCount;
            }

            if (limitedChange != *change)
            {
                decision->AdjustmentReason = AdjustmentLimitedByBounds;
                *change = limitedChange;
            }

            if (limitedChange == 0)
            {
                return NotAdjusted;
            }

            if ((limitedChange > 0 && heapCount == decision->MinHeapCountForBudget) ||
                (limitedChange < 0 && heapCount == decision->MaxHeapCountForBudget))
            {
                decision->AdjustmentReason |= AdjustmentCannotAdjustBudget;
            }

            // The heap count should change, unless one of these says otherwise.
            int metric = AdjustHeapCount;
            HeapCountAdjustment* adjustment = GetHeapCountAdjustment(data, -1);
            nuint changedIndex = adjustment->GcIndex;
            if (changedIndex != 0)
            {
                nuint gcsSinceChange = view->CurrentGcIndex - changedIndex;
                int factor = GetHeapCountChangeFrequencyFactor(view, limitedChange, changedIndex, decision);
                decision->ChangeFrequencyFactor = factor;

                float relativeChange = (float)limitedChange / heapCount;
                if (relativeChange < 0)
                {
                    relativeChange = -relativeChange;
                }

                if ((double)relativeChange < 0.2)
                {
                    // Change the budget instead, until this has happened often enough.
                    int count = (adjustment->Metric == AdjustBudget) ? adjustment->Count : 0;
                    if (count < factor * 3)
                    {
                        decision->AdjustmentReason |= AdjustmentChangeTooSmall;
                        metric = AdjustBudget;
                    }
                }
                else if (gcsSinceChange <= (nuint)(nint)(factor * HeapCountSampleSize))
                {
                    decision->AdjustmentReason |= AdjustmentChangeTooSoon;
                    metric = NotAdjusted;
                }
            }

            if (metric == AdjustHeapCount)
            {
                ResetBudgetAdjustment(data);
            }

            return metric;
        }

        // The total gen0 budget depends on the size of what survives. The factor gets smaller for larger sizes.
        private static unsafe nuint GetTotalGen0BudgetForStableSize(HeapCountView* view)
        {
            HeapCountData* data = view->Data;
            Debug.Assert(view->TotalSohStableSize > 0);
            double stableSize = (double)view->TotalSohStableSize;
            float factor = (float)(20 - view->ConserveMemory) * data->Gen0GrowthRatioPercent;
            double ratio = factor / InternalCalls.sqrt(stableSize / 1000.0 / 1000.0);
            if (ratio > data->Gen0GrowthRatioMax)
            {
                ratio = data->Gen0GrowthRatioMax;
            }

            if (ratio < data->Gen0GrowthRatioMin)
            {
                ratio = data->Gen0GrowthRatioMin;
            }

            return (nuint)(ratio * stableSize);
        }

        // Called at the end of a blocking GC before its sample is recorded. Gets the budget to use, given the budget that was
        // computed from the survival rate.
        [RuntimeExport("RhpGCHeapComputeGen0BudgetForHeapCount")]
        internal static unsafe nuint RhpGCHeapComputeGen0BudgetForHeapCount(
            HeapCountView* view, float tcp, nuint survivalBudget)
        {
            HeapCountData* data = view->Data;
            nuint maxBudget = GetTotalGen0BudgetForStableSize(view) / (nuint)view->HeapCount;
            maxBudget = (maxBudget + view->AlignmentMask) & ~view->AlignmentMask;
            if (maxBudget > data->MaxGen0NewAllocation)
            {
                maxBudget = data->MaxGen0NewAllocation;
            }

            if (maxBudget < data->MinGen0NewAllocation)
            {
                maxBudget = data->MinGen0NewAllocation;
            }

            if (survivalBudget >= maxBudget)
            {
                return maxBudget;
            }

            // There is room to increase the budget, but only do it if the tcp is above the target and close to it.
            // Do nothing if the heap count just changed.
            HeapCountAdjustment* adjustment = GetHeapCountAdjustment(data, -1);
            bool adjustedBudget = adjustment->Metric == AdjustBudget;
            nuint changedIndex = adjustment->GcIndex;
            if (view->LastBgcIndex == view->CurrentGcIndex - 1)
            {
                changedIndex++;
            }

            if (!adjustedBudget && changedIndex >= view->CurrentGcIndex - 1)
            {
                return survivalBudget;
            }

            float difference = tcp - data->TargetTcp;
            if (!adjustedBudget &&
                !(difference > 0 && (difference < 2 || (double)(difference / data->TargetTcp) < 0.4)))
            {
                return survivalBudget;
            }

            HeapCountSample* lastSample = &data->Sample0 + (data->SampleIndex + HeapCountSampleSize - 1) % HeapCountSampleSize;
            nuint lastBudget = (nuint)(nint)lastSample->Gen0BudgetPerHeap;
            float lastAllocationTime = 100.0f - tcp;
            float targetAllocationTime = 100.0f - data->TargetTcp;
            float budgetForTarget = (float)lastBudget / lastAllocationTime * targetAllocationTime;

            // If there was no time to allocate at all this is not a valid size, and the budget should be as large as possible.
            if (!(budgetForTarget >= 0 && budgetForTarget < (float)maxBudget * 2))
            {
                return maxBudget;
            }

            nuint budget = ((nuint)budgetForTarget + view->AlignmentMask) & ~view->AlignmentMask;
            if (budget < survivalBudget)
            {
                budget = survivalBudget;
            }

            return (budget < maxBudget) ? budget : maxBudget;
        }

        private static unsafe float GetMedianSampleTcp(HeapCountView* view)
        {
            HeapCountSample* samples = &view->Data->Sample0;
            float* tcps = stackalloc float[HeapCountSampleSize];
            for (int i = 0; i < HeapCountSampleSize; i++)
            {
                HeapCountSample* sample = samples + i;
                Debug.Assert(sample->ElapsedBetweenGcs > 0);
                float tcp = 0;
                if (sample->ElapsedBetweenGcs != 0)
                {
                    tcp = ((float)sample->MslWaitTime / view->HeapCount + (float)sample->GcPauseTime) * 100.0f /
                        (float)sample->ElapsedBetweenGcs;
                }

                Debug.Assert(tcp >= 0);
                tcps[i] = (tcp > 100) ? 100 : tcp;
            }

            float minTcp = tcps[0];
            nuint minSurvived = samples[0].GcSurvivedSize;
            for (int i = 1; i < HeapCountSampleSize; i++)
            {
                minTcp = (tcps[i] < minTcp) ? tcps[i] : minTcp;
                minSurvived = (samples[i].GcSurvivedSize < minSurvived) ? samples[i].GcSurvivedSize : minSurvived;
            }

            // Something temporary can affect a GC. If the survival is very stable, pick the minimum to avoid such outliers.
            if (minSurvived > 0)
            {
                for (int i = 0; i < HeapCountSampleSize; i++)
                {
                    float difference = (float)(samples[i].GcSurvivedSize - minSurvived) / (float)minSurvived;
                    if ((double)difference >= 0.15)
                    {
                        return MedianOfThree(tcps[0], tcps[1], tcps[2]);
                    }
                }
            }

            return minTcp;
        }

        private static unsafe int GetHeapCountFromSamples(HeapCountView* view, int maxHeapCount, HeapCountDecision* decision)
        {
            HeapCountData* data = view->Data;
            int heapCount = view->HeapCount;
            int newHeapCount = heapCount;

            AddRecordedTcp(data, decision->MedianTcp);
            if (!ShouldConsiderHeapCountChange(view, decision->MedianTcp, decision))
            {
                return heapCount;
            }

            decision->StableSize = view->TotalSohStableSize;
            nuint totalBudget = GetTotalGen0BudgetForStableSize(view);
            decision->MaxHeapCountForBudget = (int)(totalBudget / data->MinGen0NewAllocation);
            decision->MinHeapCountForBudget = (int)(totalBudget / data->MaxGen0NewAllocation);

            int budgetGrowth = decision->MaxHeapCountForBudget - heapCount;
            if (budgetGrowth < 0)
            {
                budgetGrowth = 0;
            }

            int maxGrowth = maxHeapCount - heapCount;
            maxGrowth = (budgetGrowth < maxGrowth) ? budgetGrowth : maxGrowth;
            int stepGrowth = GetMaxHeapCountGrowth(heapCount);
            maxGrowth = (stepGrowth < maxGrowth) ? stepGrowth : maxGrowth;

            float distance = decision->TcpToConsider - data->TargetTcp;
            float relativeDistance = distance / data->TargetTcp;
            // This is different above and below the target to avoid oscillation.
            float changeFactor = (relativeDistance > 0) ? 1.5f : 3.0f;
            int change = RoundToInt(relativeDistance / changeFactor * (float)heapCount);

            if (change > 0)
            {
                // If only the budget prevents growth and there was no gen2 GC yet, trigger one right away.
                if (budgetGrowth == 0 && data->CurrentGen2SamplesCount == 0)
                {
                    *view->TriggerInitialGen2 = (view->BgcInProgress != 0) ? (byte)0 : (byte)1;
                }

                decision->AggressivenessFactor = GetHeapCountAggressiveness(data, change);
                change *= decision->AggressivenessFactor;
            }

            if (change != 0)
            {
                // If the budget should change, the next GC does this.
                int metric = DecideHeapCountMetric(view, maxGrowth, &change, decision);
                decision->AdjustedMetric = metric;
                if (metric != AdjustHeapCount)
                {
                    change = 0;
                }

                if (metric != NotAdjusted)
                {
                    newHeapCount = heapCount + change;
                    RecordHeapCountAdjustment(data, metric, distance, change, view->CurrentGcIndex);
                }
            }

            // The decision is based on these, so start again.
            ResetTcpAccumulation(data);
            return newHeapCount;
        }

        // The gen2 samples only serve as a backstop, so this is quite crude.
        private static unsafe int GetHeapCountFromGen2Samples(HeapCountView* view, int maxHeapCount, HeapCountDecision* decision)
        {
            HeapCountData* data = view->Data;
            int heapCount = view->HeapCount;
            int newHeapCount = heapCount;
            decision->Gen2sSinceLastChange = data->CurrentGen2SamplesCount - data->Gen2LastChangedSampleCount;

            // If the other samples are processed often enough, they decide.
            if (data->CurrentSamplesCount / data->CurrentGen2SamplesCount >= 10)
            {
                return heapCount;
            }

            if (decision->MedianGen2Tcp > data->TargetGen2Tcp)
            {
                int step = (heapCount + 1) / 2;
                int room = maxHeapCount - heapCount;
                newHeapCount += (step < room) ? step : room;
                newHeapCount = (newHeapCount < maxHeapCount) ? newHeapCount : maxHeapCount;

                // If it is close to the maximum, use that.
                if (newHeapCount < maxHeapCount && maxHeapCount - newHeapCount <= maxHeapCount / 10)
                {
                    newHeapCount = maxHeapCount;
                }
            }
            else if (decision->MedianGen2Tcp < data->TargetGen2Tcp / 2 && decision->Gen2sSinceLastChange > 30)
            {
                newHeapCount -= (heapCount + 1) / 3;
            }

            if (newHeapCount != heapCount)
            {
                data->Gen2LastChangedSampleCount = data->CurrentGen2SamplesCount;
            }

            return newHeapCount;
        }

        // Sets heap_count_to_change_to and should_change_heap_count if the heap count should change.
        [RuntimeExport("RhpGCHeapCalculateNewHeapCount")]
        internal static unsafe void RhpGCHeapCalculateNewHeapCount(HeapCountView* view, HeapCountDecision* decision)
        {
            HeapCountData* data = view->Data;
            *decision = default;
            bool processSamples = data->CurrentSamplesCount >= data->ProcessedSamplesCount + HeapCountSampleSize;
            bool processGen2Samples = data->CurrentGen2SamplesCount >= data->ProcessedGen2SamplesCount + HeapCountSampleSize;
            if (!processSamples && !processGen2Samples)
            {
                return;
            }

            // Some heaps are kept in reserve if there are many.
            int maxHeapCount = view->MaxHeapCount;
            if (view->MaxHeapCount >= 16)
            {
                maxHeapCount--;
            }

            if (view->MaxHeapCount >= 64)
            {
                maxHeapCount--;
            }

            if (processGen2Samples)
            {
                decision->ProcessedGen2Samples = 1;
                decision->MedianGen2Tcp = MedianOfThree(
                    data->Gen2Sample0.GcPercent, data->Gen2Sample1.GcPercent, data->Gen2Sample2.GcPercent);
            }

            int newHeapCount;
            if (processSamples)
            {
                decision->ProcessedSamples = 1;
                decision->MedianTcp = GetMedianSampleTcp(view);
                newHeapCount = GetHeapCountFromSamples(view, maxHeapCount, decision);
                data->ProcessedSamplesCount = data->CurrentSamplesCount;
            }
            else
            {
                newHeapCount = GetHeapCountFromGen2Samples(view, maxHeapCount, decision);
            }

            if (processGen2Samples)
            {
                data->ProcessedGen2SamplesCount = data->CurrentGen2SamplesCount;
            }

            Debug.Assert(newHeapCount >= 1);
            Debug.Assert(newHeapCount <= maxHeapCount);
            decision->NewHeapCount = newHeapCount;
            if (newHeapCount != view->HeapCount)
            {
                data->HeapCountToChangeTo = newHeapCount;
                data->ShouldChangeHeapCount = 1;
            }
        }
    }
}
