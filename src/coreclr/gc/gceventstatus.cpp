// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

#include "common.h"
#include "gceventstatus.h"

Volatile<GCEventLevel> GCEventStatus::enabledLevels[2] = {GCEventLevel_None, GCEventLevel_None};
Volatile<GCEventKeyword> GCEventStatus::enabledKeywords[2] = {GCEventKeyword_None, GCEventKeyword_None};

#ifdef FEATURE_NATIVEAOT
extern "C" void F_CALL_CONV RhpGCHeapFireJoin(int32_t heap, int32_t time, int32_t type, int32_t join_id)
{
    FIRE_EVENT(GCJoin_V2, heap, time, type, join_id);
}

extern "C" void F_CALL_CONV RhpGCHeapFireMark(int32_t heap, int32_t root_kind, size_t promoted_bytes)
{
    FIRE_EVENT(GCMarkWithType, heap, root_kind, promoted_bytes);
}
#endif // FEATURE_NATIVEAOT
