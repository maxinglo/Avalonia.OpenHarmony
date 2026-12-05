#pragma once

#include <cstdint>
#include <napi/native_api.h>

namespace accessibility {
using Configure = void (*)(int64_t surface, int64_t registration, int32_t enabled);
using Invoke = void (*)(int64_t surface, int64_t registration, int32_t node);
using Action = void (*)(int64_t surface, int64_t registration, int32_t node, int32_t action);
using ActionV2 = void (*)(int64_t surface, int64_t registration, int32_t node, int32_t action,
    int32_t start, int32_t end, int32_t forward, const char* text);

int32_t Attach(napi_env env, napi_value nodeContent, int64_t surface, Configure configure, Invoke invoke, Action action,
    ActionV2 actionV2);
void Detach(int64_t surface);
}
