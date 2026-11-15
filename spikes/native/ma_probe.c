/* Thin C shim over miniaudio for spike S2, so C# only sees a few flat functions.
 * miniaudio is public domain / MIT-0 and is fetched by build.sh, not committed. */
#define MINIAUDIO_IMPLEMENTATION
#define MA_NO_DECODING
#define MA_NO_ENCODING
#define MA_NO_GENERATION
#define MA_NO_RESOURCE_MANAGER
#define MA_NO_NODE_GRAPH
#define MA_NO_ENGINE
#include "third_party/miniaudio/miniaudio.h"
#include <stdio.h>
#include <string.h>

typedef void (*fbma_callback)(const float* input, float* output, unsigned int frames);

static ma_context g_ctx;
static ma_device g_dev;
static fbma_callback g_cb;
static int g_started;

static void data_callback(ma_device* dev, void* out, const void* in, ma_uint32 frames)
{
    (void)dev;
    g_cb((const float*)in, (float*)out, frames);
}

static int find_device(ma_device_info* infos, ma_uint32 count, const char* sub, ma_device_id** id)
{
    *id = NULL;
    if (sub == NULL || sub[0] == 0) return 0;
    /* Skip PulseAudio "Monitor of ..." sources: they are the sink's output, not the device input. */
    for (ma_uint32 i = 0; i < count; i++)
        if (strstr(infos[i].name, sub) != NULL && strncmp(infos[i].name, "Monitor of", 10) != 0) { *id = &infos[i].id; return 0; }
    fprintf(stderr, "fbma: no device matches '%s'\n", sub);
    return -1;
}

/* backend: 0 = PulseAudio (pipewire-pulse), 1 = ALSA (pipewire-alsa or hw), 2 = JACK (pipewire-jack) */
int fbma_start(int backend, unsigned int frames, unsigned int periods, const char* capture_sub, const char* playback_sub, fbma_callback cb)
{
    ma_backend backends[] = { ma_backend_pulseaudio, ma_backend_alsa, ma_backend_jack };
    if (backend < 0 || backend > 2) return -1;
    if (ma_context_init(&backends[backend], 1, NULL, &g_ctx) != MA_SUCCESS) return -2;

    ma_device_info *play, *cap;
    ma_uint32 nplay, ncap;
    if (ma_context_get_devices(&g_ctx, &play, &nplay, &cap, &ncap) != MA_SUCCESS) return -3;
    for (ma_uint32 i = 0; i < ncap; i++) printf("  capture[%u]: %s\n", i, cap[i].name);
    for (ma_uint32 i = 0; i < nplay; i++) printf("  playback[%u]: %s\n", i, play[i].name);
    fflush(stdout);

    ma_device_id *cap_id, *play_id;
    if (find_device(cap, ncap, capture_sub, &cap_id) || find_device(play, nplay, playback_sub, &play_id)) return -4;

    ma_device_config cfg = ma_device_config_init(ma_device_type_duplex);
    cfg.sampleRate = 48000;
    cfg.periodSizeInFrames = frames;
    cfg.periods = periods;
    cfg.performanceProfile = ma_performance_profile_low_latency;
    cfg.noPreSilencedOutputBuffer = MA_TRUE;
    cfg.noClip = MA_TRUE;
    cfg.capture.pDeviceID = cap_id;
    cfg.capture.format = ma_format_f32;
    cfg.capture.channels = 1;
    cfg.playback.pDeviceID = play_id;
    cfg.playback.format = ma_format_f32;
    cfg.playback.channels = 1;
    cfg.dataCallback = data_callback;
    cfg.alsa.noMMap = MA_FALSE;
    g_cb = cb;
    ma_result r = ma_device_init(&g_ctx, &cfg, &g_dev);
    if (r != MA_SUCCESS) { fprintf(stderr, "fbma: ma_device_init: %s\n", ma_result_description(r)); return -5; }
    if (ma_device_start(&g_dev) != MA_SUCCESS) return -6;
    g_started = 1;
    return 0;
}

int fbma_info(char* buf, int len)
{
    if (!g_started) return snprintf(buf, len, "not started");
    char cap_name[256], play_name[256];
    ma_device_get_name(&g_dev, ma_device_type_capture, cap_name, sizeof cap_name, NULL);
    ma_device_get_name(&g_dev, ma_device_type_playback, play_name, sizeof play_name, NULL);
    return snprintf(buf, len,
        "backend %s | capture '%s': internal %u Hz, period %u x %u | playback '%s': internal %u Hz, period %u x %u",
        ma_get_backend_name(g_ctx.backend),
        cap_name, g_dev.capture.internalSampleRate, g_dev.capture.internalPeriodSizeInFrames, g_dev.capture.internalPeriods,
        play_name, g_dev.playback.internalSampleRate, g_dev.playback.internalPeriodSizeInFrames, g_dev.playback.internalPeriods);
}

void fbma_stop(void)
{
    if (g_started) { ma_device_uninit(&g_dev); g_started = 0; }
    ma_context_uninit(&g_ctx);
}
