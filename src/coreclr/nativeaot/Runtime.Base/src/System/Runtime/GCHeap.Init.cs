// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        [RuntimeExport("RhpGCHeapInitializeYieldProcessorSpinPolicy")]
        internal static unsafe void RhpGCHeapInitializeYieldProcessorSpinPolicy(
            uint* ypSpinCountUnit,
            uint* originalSpinCountUnit,
            bool* spinCountUnitConfigP,
            uint initialSpinCountUnit,
            long spinCountUnitFromConfig,
            int dynamicAdaptationMode,
            int dynamicAdaptationToApplicationSizes,
            uint dynamicAdaptationEnabled)
        {
            *ypSpinCountUnit = initialSpinCountUnit;

            bool spinCountUnitConfig = (spinCountUnitFromConfig > 0) && (spinCountUnitFromConfig <= MaxYpSpinCountUnit);
            *spinCountUnitConfigP = spinCountUnitConfig;
            if (spinCountUnitConfig)
            {
                *ypSpinCountUnit = (uint)(int)spinCountUnitFromConfig;
            }

            *originalSpinCountUnit = *ypSpinCountUnit;

            if ((dynamicAdaptationEnabled != 0) &&
                (dynamicAdaptationMode == dynamicAdaptationToApplicationSizes) &&
                (!*spinCountUnitConfigP))
            {
                *ypSpinCountUnit = 10;
            }
        }

    }
}
