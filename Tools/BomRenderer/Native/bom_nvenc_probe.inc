// Included once by the pinned video_encoder_factory.cpp. Additive diagnostic ABI only.
#include <atomic>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <chrono>

static std::atomic<uint64_t> bom_nvenc_init_failures{0};

static long long BomNvencUnixMs() {
  return std::chrono::duration_cast<std::chrono::milliseconds>(
      std::chrono::system_clock::now().time_since_epoch()).count();
}

static bool BomNvencRequired() {
  const char* required = std::getenv("LIVEKIT_BOM_NVENC_REQUIRED");
  return required && std::strcmp(required, "1") == 0;
}

extern "C" void livekit_bom_nvenc_init_failed_native_v1(const char* reason) {
  bom_nvenc_init_failures.fetch_add(1, std::memory_order_relaxed);
  std::fprintf(stderr, "[BOM NVENC] unixMs=%lld initFailed=true reason=%s\n",
               BomNvencUnixMs(), reason ? reason : "unknown");
}

extern "C" uint64_t livekit_bom_nvenc_failures_native_v1() {
  return bom_nvenc_init_failures.load(std::memory_order_relaxed);
}

#if defined(USE_NVIDIA_VIDEO_CODEC)
#include <dlfcn.h>
#include <vector>
#include "nvidia/cuda_context.h"
#include "nvEncodeAPI.h"
#endif

extern "C" uint32_t livekit_bom_nvenc_sessions_native_v1(uint32_t count) {
#if defined(USE_NVIDIA_VIDEO_CODEC)
  if (count < 1 || count > 3 || !livekit_ffi::CudaContext::IsAvailable()) {
    std::fprintf(stderr, "[BOM NVENC probe] CUDA unavailable or invalid requested session count.\n");
    return 0;
  }
  void* library = dlopen("libnvidia-encode.so.1", RTLD_NOW);
  if (!library) {
    std::fprintf(stderr, "[BOM NVENC probe] dlopen libnvidia-encode.so.1 failed: %s\n", dlerror());
    return 0;
  }
  auto create_api = reinterpret_cast<NVENCSTATUS(NVENCAPI*)(NV_ENCODE_API_FUNCTION_LIST*)>(
      dlsym(library, "NvEncodeAPICreateInstance"));
  auto max_api = reinterpret_cast<NVENCSTATUS(NVENCAPI*)(uint32_t*)>(
      dlsym(library, "NvEncodeAPIGetMaxSupportedVersion"));
  NV_ENCODE_API_FUNCTION_LIST functions = {NV_ENCODE_API_FUNCTION_LIST_VER};
  CUcontext context = nullptr;
  void* sessions[3] = {};
  uint32_t opened = 0;
  bool h264_supported = false;
  do {
    uint32_t maximum = 0;
    if (!create_api || !max_api || max_api(&maximum) != NV_ENC_SUCCESS) break;
    uint32_t required = (NVENCAPI_MAJOR_VERSION << 4) | NVENCAPI_MINOR_VERSION;
    std::fprintf(stderr, "[BOM NVENC probe] sdkAPI=%u driverMaximumAPI=%u\n", required, maximum);
    if (required > maximum || create_api(&functions) != NV_ENC_SUCCESS) break;
    CUdevice device;
    if (cuInit(0) != CUDA_SUCCESS || cuDeviceGet(&device, 0) != CUDA_SUCCESS) break;
    char name[256] = {};
    cuDeviceGetName(name, sizeof(name), device);
    std::fprintf(stderr, "[BOM NVENC probe] unixMs=%lld deviceOrdinal=0 gpuName=%s\n", BomNvencUnixMs(), name);
#if CUDA_VERSION >= 13000
    CUresult status = cuCtxCreate(&context, nullptr, 0, device);
#else
    CUresult status = cuCtxCreate(&context, 0, device);
#endif
    std::fprintf(stderr, "[BOM NVENC probe] cudaContextStatus=%d deviceOrdinal=0\n", status);
    if (status != CUDA_SUCCESS || !context) break;
    for (uint32_t index = 0; index < count; ++index) {
      NV_ENC_OPEN_ENCODE_SESSION_EX_PARAMS parameters = {NV_ENC_OPEN_ENCODE_SESSION_EX_PARAMS_VER};
      parameters.device = context;
      parameters.deviceType = NV_ENC_DEVICE_TYPE_CUDA;
      parameters.apiVersion = NVENCAPI_VERSION;
      NVENCSTATUS result = functions.nvEncOpenEncodeSessionEx(&parameters, &sessions[index]);
      std::fprintf(stderr, "[BOM NVENC probe] session=%u requested=%u status=%d\n", index + 1, count, result);
      if (result != NV_ENC_SUCCESS || !sessions[index]) break;
      ++opened;
    }
    if (!opened) break;
    uint32_t available = 0;
    if (functions.nvEncGetEncodeGUIDCount(sessions[0], &available) != NV_ENC_SUCCESS || !available) break;
    std::vector<GUID> codecs(available);
    uint32_t written = 0;
    if (functions.nvEncGetEncodeGUIDs(sessions[0], codecs.data(), available, &written) != NV_ENC_SUCCESS) break;
    for (uint32_t index = 0; index < written && index < available; ++index) {
      if (std::memcmp(&codecs[index], &NV_ENC_CODEC_H264_GUID, sizeof(GUID)) == 0) h264_supported = true;
    }
  } while (false);
  for (auto session : sessions) {
    if (session) functions.nvEncDestroyEncoder(session);
  }
  if (context) cuCtxDestroy(context);
  dlclose(library);
  std::fprintf(stderr, "[BOM NVENC probe] simultaneousSessions=%u h264Supported=%d; not an encode test.\n",
               opened, h264_supported ? 1 : 0);
  return h264_supported ? opened : 0;
#else
  (void)count;
  std::fprintf(stderr, "[BOM NVENC probe] NVIDIA backend was not compiled.\n");
  return 0;
#endif
}
