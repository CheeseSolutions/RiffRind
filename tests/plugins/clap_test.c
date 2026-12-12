// A minimal CLAP effect for the host tests: stereo gain with a "gain" (0..4, plain) and a stepped "mode"
// (0: gain, 1: invert the right channel) parameter, state, latency, a timer and on_main_thread bookkeeping.
// Records which thread called what, so the tests can check the host's threading.
#include <clap/clap.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef struct {
    clap_plugin_t plugin;
    const clap_host_t *host;
    const clap_host_thread_check_t *threads;
    const clap_host_params_t *host_params;
    const clap_host_timer_support_t *timers;
    double gain, mode;
    int active, processing, timer_ticks, main_thread_calls, thread_errors;
    clap_id timer;
    uint32_t latency;
    int emit_gain_change; // next process: report a parameter change, as a GUI edit would
} test_plugin;

static int main_ok(test_plugin *p) { return !p->threads || p->threads->is_main_thread(p->host); }
static int audio_ok(test_plugin *p) { return !p->threads || p->threads->is_audio_thread(p->host); }
#define CHECK(cond) do { if (!(cond)) p->thread_errors++; } while (0)
#define SELF test_plugin *p = (test_plugin *)plugin->plugin_data

static bool init(const clap_plugin_t *plugin) {
    SELF;
    p->threads = p->host->get_extension(p->host, CLAP_EXT_THREAD_CHECK);
    p->host_params = p->host->get_extension(p->host, CLAP_EXT_PARAMS);
    p->timers = p->host->get_extension(p->host, CLAP_EXT_TIMER_SUPPORT);
    CHECK(main_ok(p));
    if (p->timers) p->timers->register_timer(p->host, 10, &p->timer);
    return true;
}
static void destroy(const clap_plugin_t *plugin) {
    SELF;
    if (p->timers) p->timers->unregister_timer(p->host, p->timer);
    free(p);
}
static bool activate(const clap_plugin_t *plugin, double rate, uint32_t minf, uint32_t maxf) {
    SELF; CHECK(main_ok(p)); (void)rate; (void)minf; (void)maxf;
    p->active = 1;
    return true;
}
static void deactivate(const clap_plugin_t *plugin) { SELF; CHECK(main_ok(p)); p->active = 0; }
static bool start_processing(const clap_plugin_t *plugin) { SELF; CHECK(audio_ok(p)); p->processing = 1; return true; }
static void stop_processing(const clap_plugin_t *plugin) { SELF; CHECK(audio_ok(p)); p->processing = 0; }
static void reset(const clap_plugin_t *plugin) { (void)plugin; }

static void apply(test_plugin *p, const clap_event_header_t *h) {
    if (h->space_id != CLAP_CORE_EVENT_SPACE_ID || h->type != CLAP_EVENT_PARAM_VALUE) return;
    const clap_event_param_value_t *e = (const clap_event_param_value_t *)h;
    if (e->param_id == 1) p->gain = e->value;
    if (e->param_id == 2) p->mode = e->value;
}

static clap_process_status process(const clap_plugin_t *plugin, const clap_process_t *proc) {
    SELF; CHECK(audio_ok(p)); CHECK(p->processing);
    uint32_t n = proc->in_events->size(proc->in_events);
    for (uint32_t i = 0; i < n; i++) apply(p, proc->in_events->get(proc->in_events, i));
    if (p->emit_gain_change) {
        clap_event_param_value_t e = { { sizeof e, 0, CLAP_CORE_EVENT_SPACE_ID, CLAP_EVENT_PARAM_VALUE, 0 }, 1, NULL, -1, -1, -1, -1, 3.0 };
        proc->out_events->try_push(proc->out_events, &e.header);
        p->gain = 3.0;
        p->emit_gain_change = 0;
    }
    const clap_audio_buffer_t *in = &proc->audio_inputs[0];
    clap_audio_buffer_t *out = &proc->audio_outputs[0];
    for (uint32_t c = 0; c < out->channel_count; c++) {
        const float *src = in->data32[c < in->channel_count ? c : 0];
        float g = (float)p->gain * (c == 1 && p->mode >= 0.5 ? -1.0f : 1.0f);
        for (uint32_t i = 0; i < proc->frames_count; i++) out->data32[c][i] = src[i] * g;
    }
    return CLAP_PROCESS_CONTINUE;
}

// params
static uint32_t params_count(const clap_plugin_t *plugin) { (void)plugin; return 2; }
static bool params_info(const clap_plugin_t *plugin, uint32_t index, clap_param_info_t *info) {
    (void)plugin;
    memset(info, 0, sizeof *info);
    if (index == 0) {
        info->id = 1; info->flags = CLAP_PARAM_IS_AUTOMATABLE;
        strcpy(info->name, "Gain"); strcpy(info->module, "Main");
        info->min_value = 0; info->max_value = 4; info->default_value = 1;
    } else if (index == 1) {
        info->id = 2; info->flags = CLAP_PARAM_IS_STEPPED | CLAP_PARAM_IS_ENUM;
        strcpy(info->name, "Mode");
        info->min_value = 0; info->max_value = 1; info->default_value = 0;
    } else return false;
    return true;
}
static bool params_value(const clap_plugin_t *plugin, clap_id id, double *value) {
    SELF; CHECK(main_ok(p));
    if (id == 1) { *value = p->gain; return true; }
    if (id == 2) { *value = p->mode; return true; }
    return false;
}
static bool params_text(const clap_plugin_t *plugin, clap_id id, double value, char *buf, uint32_t cap) {
    (void)plugin;
    if (id == 1) snprintf(buf, cap, "%.2fx", value);
    else if (id == 2) snprintf(buf, cap, "%s", value >= 0.5 ? "Invert R" : "Normal");
    else return false;
    return true;
}
static bool params_from_text(const clap_plugin_t *plugin, clap_id id, const char *text, double *value) {
    (void)plugin; (void)id; *value = atof(text); return true;
}
static void params_flush(const clap_plugin_t *plugin, const clap_input_events_t *in, const clap_output_events_t *out) {
    SELF; (void)out; CHECK(!p->processing);
    uint32_t n = in->size(in);
    for (uint32_t i = 0; i < n; i++) apply(p, in->get(in, i));
}
static const clap_plugin_params_t params = { params_count, params_info, params_value, params_text, params_from_text, params_flush };

// audio ports: one stereo in, one stereo out
static uint32_t ports_count(const clap_plugin_t *plugin, bool is_input) { (void)plugin; (void)is_input; return 1; }
static bool ports_get(const clap_plugin_t *plugin, uint32_t index, bool is_input, clap_audio_port_info_t *info) {
    (void)plugin;
    if (index != 0) return false;
    memset(info, 0, sizeof *info);
    info->id = is_input ? 0 : 1;
    strcpy(info->name, is_input ? "In" : "Out");
    info->flags = CLAP_AUDIO_PORT_IS_MAIN;
    info->channel_count = 2;
    info->port_type = CLAP_PORT_STEREO;
    info->in_place_pair = CLAP_INVALID_ID;
    return true;
}
static const clap_plugin_audio_ports_t ports = { ports_count, ports_get };

// state: "gain mode" as text
static bool state_save(const clap_plugin_t *plugin, const clap_ostream_t *stream) {
    SELF; CHECK(main_ok(p));
    char buf[64];
    int n = snprintf(buf, sizeof buf, "%.17g %.17g", p->gain, p->mode);
    return stream->write(stream, buf, (uint64_t)n) == n;
}
static bool state_load(const clap_plugin_t *plugin, const clap_istream_t *stream) {
    SELF; CHECK(main_ok(p));
    char buf[64] = {0};
    int64_t total = 0, r;
    while (total < 63 && (r = stream->read(stream, buf + total, (uint64_t)(63 - total))) > 0) total += r;
    return sscanf(buf, "%lf %lf", &p->gain, &p->mode) == 2;
}
static const clap_plugin_state_t state = { state_save, state_load };

static uint32_t latency_get(const clap_plugin_t *plugin) { SELF; return p->latency; }
static const clap_plugin_latency_t latency = { latency_get };

static void on_timer(const clap_plugin_t *plugin, clap_id id) { SELF; CHECK(main_ok(p)); if (id == p->timer) p->timer_ticks++; }
static const clap_plugin_timer_support_t timer = { on_timer };

static const void *get_extension(const clap_plugin_t *plugin, const char *id) {
    (void)plugin;
    if (!strcmp(id, CLAP_EXT_PARAMS)) return &params;
    if (!strcmp(id, CLAP_EXT_AUDIO_PORTS)) return &ports;
    if (!strcmp(id, CLAP_EXT_STATE)) return &state;
    if (!strcmp(id, CLAP_EXT_LATENCY)) return &latency;
    if (!strcmp(id, CLAP_EXT_TIMER_SUPPORT)) return &timer;
    return NULL;
}
static void on_main_thread(const clap_plugin_t *plugin) { SELF; CHECK(main_ok(p)); p->main_thread_calls++; }

static const char *features[] = { CLAP_PLUGIN_FEATURE_AUDIO_EFFECT, CLAP_PLUGIN_FEATURE_UTILITY, NULL };
static const clap_plugin_descriptor_t desc = {
    CLAP_VERSION_INIT, "org.riffrind.test-gain", "Test Gain", "RiffRind", "", "", "", "1.0", "Host test plugin", features,
};
static const char *features2[] = { CLAP_PLUGIN_FEATURE_INSTRUMENT, NULL };
static const clap_plugin_descriptor_t desc2 = {
    CLAP_VERSION_INIT, "org.riffrind.test-synth", "Test Synth", "RiffRind", "", "", "", "1.0", "Not an effect", features2,
};

static const clap_plugin_t *create(const struct clap_plugin_factory *f, const clap_host_t *host, const char *id) {
    (void)f;
    if (strcmp(id, desc.id)) return NULL;
    test_plugin *p = calloc(1, sizeof *p);
    p->host = host; p->gain = 1; p->latency = 32;
    p->plugin = (clap_plugin_t){ &desc, p, init, destroy, activate, deactivate, start_processing, stop_processing, reset, process, get_extension, on_main_thread };
    return &p->plugin;
}
static uint32_t count(const struct clap_plugin_factory *f) { (void)f; return 2; }
static const clap_plugin_descriptor_t *descriptor(const struct clap_plugin_factory *f, uint32_t i) { (void)f; return i == 0 ? &desc : i == 1 ? &desc2 : NULL; }
static const clap_plugin_factory_t factory = { count, descriptor, create };

static int inits;
static bool entry_init(const char *path) { (void)path; inits++; return true; }
static void entry_deinit(void) { inits--; }
static const void *get_factory(const char *id) { return strcmp(id, CLAP_PLUGIN_FACTORY_ID) ? NULL : &factory; }
CLAP_EXPORT const clap_plugin_entry_t clap_entry = { CLAP_VERSION_INIT, entry_init, entry_deinit, get_factory };

// Test hooks (not CLAP): read the plugin's view of things.
CLAP_EXPORT int test_inits(void) { return inits; }
CLAP_EXPORT int test_info(const clap_plugin_t *plugin, int what) {
    SELF;
    switch (what) {
        case 0: return p->thread_errors;
        case 1: return p->timer_ticks;
        case 2: return p->main_thread_calls;
        case 3: return p->active;
        case 4: return p->processing;
        default: return -1;
    }
}
CLAP_EXPORT void test_poke(const clap_plugin_t *plugin, int what) {
    SELF;
    if (what == 0) p->host->request_callback(p->host);
    if (what == 1) p->emit_gain_change = 1;
    if (what == 2) { p->latency = 64; const clap_host_latency_t *l = p->host->get_extension(p->host, CLAP_EXT_LATENCY); if (l) l->changed(p->host); }
}
