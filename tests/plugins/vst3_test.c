// A minimal VST3 effect for the host tests, in C against the VST3 C API. One object is the component, the audio
// processor and the edit controller (as small plugins often are). Parameters (normalized): 1 "Gain" (gain = 4n,
// default 0.25 = 1x) and 2 "Mode" (1 step: invert the right channel). State: the two values. Latency 16.
#include <vst3_c_api.h>
#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#if defined(_WIN32)
#define EXPORT __declspec(dllexport)
#else
#define EXPORT __attribute__((visibility("default")))
#endif
#define OK Steinberg_kResultOk
#define FALSE_ Steinberg_kResultFalse
#define NOT_IMPL Steinberg_kNotImplemented

static int same_iid(const Steinberg_TUID a, const Steinberg_TUID b) { return memcmp(a, b, 16) == 0; }

static const Steinberg_TUID gain_cid = SMTG_INLINE_UID(0x46524554, 0x42555A5A, 0x54455354, 0x4741494E);
static const Steinberg_TUID synth_cid = SMTG_INLINE_UID(0x46524554, 0x42555A5A, 0x54455354, 0x53594E54);

typedef struct {
    Steinberg_Vst_IComponent component;
    Steinberg_Vst_IAudioProcessor processor;
    Steinberg_Vst_IEditController controller;
    int refs;
    double gain_n, mode_n;          // processor's values
    double ctrl_gain_n, ctrl_mode_n; // controller's values
    struct Steinberg_Vst_IComponentHandler *handler;
    struct Steinberg_FUnknown *host;
    int active, processing, process_calls, zero_sample_calls, latency, emit_output;
    double rate;
    int max_block;
} plug;

#define FROM(iface, ptr) ((plug *)((char *)(ptr) - offsetof(plug, iface)))

static void to_string128(Steinberg_Vst_String128 out, const char *s) {
    size_t i = 0;
    for (; s[i] && i < 127; i++) out[i] = (Steinberg_char16)s[i];
    out[i] = 0;
}

// ---- FUnknown (shared) ----
static Steinberg_tresult query(plug *p, const Steinberg_TUID iid, void **obj) {
    if (same_iid(iid, Steinberg_FUnknown_iid) || same_iid(iid, Steinberg_IPluginBase_iid) || same_iid(iid, Steinberg_Vst_IComponent_iid))
        *obj = &p->component;
    else if (same_iid(iid, Steinberg_Vst_IAudioProcessor_iid)) *obj = &p->processor;
    else if (same_iid(iid, Steinberg_Vst_IEditController_iid)) *obj = &p->controller;
    else { *obj = NULL; return Steinberg_kNoInterface; }
    p->refs++;
    return OK;
}
static Steinberg_uint32 add_ref(plug *p) { return ++p->refs; }
static Steinberg_uint32 release(plug *p) {
    int r = --p->refs;
    if (r == 0) free(p);
    return r;
}

// ---- IComponent ----
static Steinberg_tresult c_qi(void *t, const Steinberg_TUID iid, void **obj) { return query(FROM(component, t), iid, obj); }
static Steinberg_uint32 c_add(void *t) { return add_ref(FROM(component, t)); }
static Steinberg_uint32 c_rel(void *t) { return release(FROM(component, t)); }
static Steinberg_tresult c_init(void *t, struct Steinberg_FUnknown *ctx) { FROM(component, t)->host = ctx; return OK; }
static Steinberg_tresult c_term(void *t) { (void)t; return OK; }
static Steinberg_tresult c_ctrl_cid(void *t, Steinberg_TUID cid) { (void)t; (void)cid; return FALSE_; }
static Steinberg_tresult c_io(void *t, Steinberg_Vst_IoMode m) { (void)t; (void)m; return OK; }
static Steinberg_int32 c_bus_count(void *t, Steinberg_Vst_MediaType type, Steinberg_Vst_BusDirection dir) {
    (void)t; (void)dir;
    return type == Steinberg_Vst_MediaTypes_kAudio ? 1 : 0;
}
static Steinberg_tresult c_bus_info(void *t, Steinberg_Vst_MediaType type, Steinberg_Vst_BusDirection dir, Steinberg_int32 index, struct Steinberg_Vst_BusInfo *bus) {
    (void)t;
    if (type != Steinberg_Vst_MediaTypes_kAudio || index != 0) return FALSE_;
    memset(bus, 0, sizeof *bus);
    bus->mediaType = type;
    bus->direction = dir;
    bus->channelCount = 2;
    to_string128(bus->name, dir == Steinberg_Vst_BusDirections_kInput ? "In" : "Out");
    bus->busType = Steinberg_Vst_BusTypes_kMain;
    bus->flags = Steinberg_Vst_BusInfo_BusFlags_kDefaultActive;
    return OK;
}
static Steinberg_tresult c_routing(void *t, struct Steinberg_Vst_RoutingInfo *a, struct Steinberg_Vst_RoutingInfo *b) { (void)t; (void)a; (void)b; return NOT_IMPL; }
static Steinberg_tresult c_activate_bus(void *t, Steinberg_Vst_MediaType a, Steinberg_Vst_BusDirection b, Steinberg_int32 c, Steinberg_TBool d) { (void)t; (void)a; (void)b; (void)c; (void)d; return OK; }
static Steinberg_tresult c_set_active(void *t, Steinberg_TBool state) { FROM(component, t)->active = state; return OK; }

static Steinberg_tresult read_values(struct Steinberg_IBStream *s, double *a, double *b) {
    double v[2];
    Steinberg_int32 n = 0;
    if (s->lpVtbl->read(s, v, sizeof v, &n) != OK || n != (Steinberg_int32)sizeof v) return FALSE_;
    *a = v[0]; *b = v[1];
    return OK;
}
static Steinberg_tresult c_set_state(void *t, struct Steinberg_IBStream *s) { plug *p = FROM(component, t); return read_values(s, &p->gain_n, &p->mode_n); }
static Steinberg_tresult c_get_state(void *t, struct Steinberg_IBStream *s) {
    plug *p = FROM(component, t);
    double v[2] = { p->gain_n, p->mode_n };
    Steinberg_int32 n = 0;
    return s->lpVtbl->write(s, v, sizeof v, &n) == OK && n == (Steinberg_int32)sizeof v ? OK : FALSE_;
}
static Steinberg_Vst_IComponentVtbl component_vtbl = {
    c_qi, c_add, c_rel, c_init, c_term, c_ctrl_cid, c_io, c_bus_count, c_bus_info, c_routing, c_activate_bus, c_set_active, c_set_state, c_get_state,
};

// ---- IAudioProcessor ----
static Steinberg_tresult p_qi(void *t, const Steinberg_TUID iid, void **obj) { return query(FROM(processor, t), iid, obj); }
static Steinberg_uint32 p_add(void *t) { return add_ref(FROM(processor, t)); }
static Steinberg_uint32 p_rel(void *t) { return release(FROM(processor, t)); }
static Steinberg_tresult p_set_arr(void *t, Steinberg_Vst_SpeakerArrangement *in, Steinberg_int32 nin, Steinberg_Vst_SpeakerArrangement *out, Steinberg_int32 nout) {
    (void)t;
    return nin == 1 && nout == 1 && in[0] == Steinberg_Vst_SpeakerArr_kStereo && out[0] == Steinberg_Vst_SpeakerArr_kStereo ? OK : FALSE_;
}
static Steinberg_tresult p_get_arr(void *t, Steinberg_Vst_BusDirection d, Steinberg_int32 i, Steinberg_Vst_SpeakerArrangement *arr) { (void)t; (void)d; (void)i; *arr = Steinberg_Vst_SpeakerArr_kStereo; return OK; }
static Steinberg_tresult p_can_size(void *t, Steinberg_int32 size) { (void)t; return size == Steinberg_Vst_SymbolicSampleSizes_kSample32 ? OK : FALSE_; }
static Steinberg_uint32 p_latency(void *t) { return (Steinberg_uint32)FROM(processor, t)->latency; }
static Steinberg_tresult p_setup(void *t, struct Steinberg_Vst_ProcessSetup *s) {
    plug *p = FROM(processor, t);
    p->rate = s->sampleRate;
    p->max_block = s->maxSamplesPerBlock;
    return s->symbolicSampleSize == Steinberg_Vst_SymbolicSampleSizes_kSample32 ? OK : FALSE_;
}
static Steinberg_tresult p_set_processing(void *t, Steinberg_TBool state) { FROM(processor, t)->processing = state; return OK; }

static Steinberg_tresult p_process(void *t, struct Steinberg_Vst_ProcessData *d) {
    plug *p = FROM(processor, t);
    struct Steinberg_Vst_IParameterChanges *changes = d->inputParameterChanges;
    if (changes) {
        Steinberg_int32 n = changes->lpVtbl->getParameterCount(changes);
        for (Steinberg_int32 i = 0; i < n; i++) {
            struct Steinberg_Vst_IParamValueQueue *q = changes->lpVtbl->getParameterData(changes, i);
            Steinberg_int32 points = q->lpVtbl->getPointCount(q), offset;
            Steinberg_Vst_ParamValue v;
            if (points <= 0 || q->lpVtbl->getPoint(q, points - 1, &offset, &v) != OK) continue;
            Steinberg_Vst_ParamID id = q->lpVtbl->getParameterId(q);
            if (id == 1) p->gain_n = v;
            if (id == 2) p->mode_n = v;
        }
    }
    if (d->numSamples == 0) { p->zero_sample_calls++; return OK; }
    p->process_calls++;
    if (p->emit_output && d->outputParameterChanges) {
        Steinberg_Vst_ParamID id = 1;
        Steinberg_int32 qi = 0, pi = 0;
        struct Steinberg_Vst_IParamValueQueue *q = d->outputParameterChanges->lpVtbl->addParameterData(d->outputParameterChanges, &id, &qi);
        if (q) q->lpVtbl->addPoint(q, 0, 0.5, &pi);
        p->gain_n = 0.5;
        p->emit_output = 0;
    }
    if (d->numInputs < 1 || d->numOutputs < 1) return FALSE_;
    struct Steinberg_Vst_AudioBusBuffers *in = &d->inputs[0], *out = &d->outputs[0];
    for (Steinberg_int32 c = 0; c < out->numChannels; c++) {
        float *src = in->Steinberg_Vst_AudioBusBuffers_channelBuffers32[c < in->numChannels ? c : 0];
        float *dst = out->Steinberg_Vst_AudioBusBuffers_channelBuffers32[c];
        float g = (float)(4.0 * p->gain_n) * (c == 1 && p->mode_n >= 0.5 ? -1.0f : 1.0f);
        for (Steinberg_int32 i = 0; i < d->numSamples; i++) dst[i] = src[i] * g;
    }
    return OK;
}
static Steinberg_uint32 p_tail(void *t) { (void)t; return 0; }
static Steinberg_Vst_IAudioProcessorVtbl processor_vtbl = {
    p_qi, p_add, p_rel, p_set_arr, p_get_arr, p_can_size, p_latency, p_setup, p_set_processing, p_process, p_tail,
};

// ---- IEditController ----
static Steinberg_tresult e_qi(void *t, const Steinberg_TUID iid, void **obj) { return query(FROM(controller, t), iid, obj); }
static Steinberg_uint32 e_add(void *t) { return add_ref(FROM(controller, t)); }
static Steinberg_uint32 e_rel(void *t) { return release(FROM(controller, t)); }
static Steinberg_tresult e_init(void *t, struct Steinberg_FUnknown *ctx) { (void)t; (void)ctx; return OK; }
static Steinberg_tresult e_term(void *t) { (void)t; return OK; }
static Steinberg_tresult e_set_comp_state(void *t, struct Steinberg_IBStream *s) { plug *p = FROM(controller, t); return read_values(s, &p->ctrl_gain_n, &p->ctrl_mode_n); }
static Steinberg_tresult e_set_state(void *t, struct Steinberg_IBStream *s) {
    (void)t;
    char magic[4];
    Steinberg_int32 n = 0;
    return s->lpVtbl->read(s, magic, 4, &n) == OK && n == 4 && !memcmp(magic, "CTRL", 4) ? OK : FALSE_;
}
static Steinberg_tresult e_get_state(void *t, struct Steinberg_IBStream *s) { (void)t; Steinberg_int32 n = 0; return s->lpVtbl->write(s, "CTRL", 4, &n); }
static Steinberg_int32 e_param_count(void *t) { (void)t; return 2; }
static Steinberg_tresult e_param_info(void *t, Steinberg_int32 index, struct Steinberg_Vst_ParameterInfo *info) {
    (void)t;
    memset(info, 0, sizeof *info);
    if (index == 0) {
        info->id = 1; to_string128(info->title, "Gain"); to_string128(info->shortTitle, "Gain"); to_string128(info->units, "x");
        info->stepCount = 0; info->defaultNormalizedValue = 0.25; info->flags = Steinberg_Vst_ParameterInfo_ParameterFlags_kCanAutomate;
    } else if (index == 1) {
        info->id = 2; to_string128(info->title, "Mode");
        info->stepCount = 1; info->defaultNormalizedValue = 0; info->flags = Steinberg_Vst_ParameterInfo_ParameterFlags_kIsList;
    } else return FALSE_;
    return OK;
}
static Steinberg_tresult e_string(void *t, Steinberg_Vst_ParamID id, Steinberg_Vst_ParamValue v, Steinberg_Vst_String128 s) {
    (void)t;
    char buf[64];
    if (id == 1) snprintf(buf, sizeof buf, "%.2fx", 4.0 * v);
    else if (id == 2) snprintf(buf, sizeof buf, "%s", v >= 0.5 ? "Invert R" : "Normal");
    else return FALSE_;
    to_string128(s, buf);
    return OK;
}
static Steinberg_tresult e_from_string(void *t, Steinberg_Vst_ParamID id, Steinberg_Vst_TChar *s, Steinberg_Vst_ParamValue *v) { (void)t; (void)id; (void)s; (void)v; return NOT_IMPL; }
static Steinberg_Vst_ParamValue e_to_plain(void *t, Steinberg_Vst_ParamID id, Steinberg_Vst_ParamValue v) { (void)t; return id == 1 ? 4 * v : v; }
static Steinberg_Vst_ParamValue e_to_norm(void *t, Steinberg_Vst_ParamID id, Steinberg_Vst_ParamValue v) { (void)t; return id == 1 ? v / 4 : v; }
static Steinberg_Vst_ParamValue e_get_norm(void *t, Steinberg_Vst_ParamID id) { plug *p = FROM(controller, t); return id == 1 ? p->ctrl_gain_n : p->ctrl_mode_n; }
static Steinberg_tresult e_set_norm(void *t, Steinberg_Vst_ParamID id, Steinberg_Vst_ParamValue v) {
    plug *p = FROM(controller, t);
    if (id == 1) p->ctrl_gain_n = v; else if (id == 2) p->ctrl_mode_n = v; else return FALSE_;
    return OK;
}
static Steinberg_tresult e_set_handler(void *t, struct Steinberg_Vst_IComponentHandler *h) { FROM(controller, t)->handler = h; return OK; }
static struct Steinberg_IPlugView *e_create_view(void *t, Steinberg_FIDString name) { (void)t; (void)name; return NULL; }
static Steinberg_Vst_IEditControllerVtbl controller_vtbl = {
    e_qi, e_add, e_rel, e_init, e_term, e_set_comp_state, e_set_state, e_get_state, e_param_count, e_param_info, e_string,
    e_from_string, e_to_plain, e_to_norm, e_get_norm, e_set_norm, e_set_handler, e_create_view,
};

// ---- factory ----
static Steinberg_tresult f_qi(void *t, const Steinberg_TUID iid, void **obj) {
    if (same_iid(iid, Steinberg_FUnknown_iid) || same_iid(iid, Steinberg_IPluginFactory_iid) || same_iid(iid, Steinberg_IPluginFactory2_iid)) { *obj = t; return OK; }
    *obj = NULL;
    return Steinberg_kNoInterface;
}
static Steinberg_uint32 f_ref(void *t) { (void)t; return 1; }
static Steinberg_tresult f_info(void *t, struct Steinberg_PFactoryInfo *info) {
    (void)t;
    memset(info, 0, sizeof *info);
    strcpy(info->vendor, "RiffRind");
    return OK;
}
static Steinberg_int32 f_count(void *t) { (void)t; return 2; }
static void fill_info(Steinberg_int32 i, struct Steinberg_PClassInfo *info) {
    memset(info, 0, sizeof *info);
    memcpy(info->cid, i == 0 ? gain_cid : synth_cid, 16);
    info->cardinality = Steinberg_PClassInfo_ClassCardinality_kManyInstances;
    strcpy(info->category, "Audio Module Class");
    strcpy(info->name, i == 0 ? "Test Gain 3" : "Test Synth 3");
}
static Steinberg_tresult f_class(void *t, Steinberg_int32 i, struct Steinberg_PClassInfo *info) {
    (void)t;
    if (i < 0 || i > 1) return FALSE_;
    fill_info(i, info);
    return OK;
}
static Steinberg_tresult f_class2(void *t, Steinberg_int32 i, struct Steinberg_PClassInfo2 *info) {
    (void)t;
    if (i < 0 || i > 1) return FALSE_;
    struct Steinberg_PClassInfo base;
    fill_info(i, &base);
    memset(info, 0, sizeof *info);
    memcpy(info->cid, base.cid, 16);
    info->cardinality = base.cardinality;
    strcpy(info->category, base.category);
    strcpy(info->name, base.name);
    strcpy(info->subCategories, i == 0 ? "Fx|Tools" : "Instrument|Synth");
    strcpy(info->vendor, "RiffRind");
    strcpy(info->version, "1.0.0");
    strcpy(info->sdkVersion, "VST 3.8.0");
    return OK;
}
static Steinberg_tresult f_create(void *t, Steinberg_FIDString cid, Steinberg_FIDString iid, void **obj) {
    (void)t;
    *obj = NULL;
    if (memcmp(cid, gain_cid, 16)) return FALSE_;
    plug *p = calloc(1, sizeof *p);
    p->component.lpVtbl = &component_vtbl;
    p->processor.lpVtbl = &processor_vtbl;
    p->controller.lpVtbl = &controller_vtbl;
    p->gain_n = p->ctrl_gain_n = 0.25;
    p->latency = 16;
    Steinberg_tresult r = query(p, (const char *)iid, obj);
    if (r != OK) free(p);
    return r;
}
static Steinberg_IPluginFactory2Vtbl factory_vtbl = { f_qi, f_ref, f_ref, f_info, f_count, f_class, f_create, f_class2 };
static Steinberg_IPluginFactory2 factory = { &factory_vtbl };

static int entries;
EXPORT Steinberg_IPluginFactory *GetPluginFactory(void) { return (Steinberg_IPluginFactory *)&factory; }
EXPORT int ModuleEntry(void *handle) { (void)handle; entries++; return 1; }
EXPORT int ModuleExit(void) { entries--; return 1; }

// Test hooks: read and poke the plugin (p is the IComponent pointer).
EXPORT int vst3_test_entries(void) { return entries; }
EXPORT double vst3_test_info(void *component, int what) {
    plug *p = FROM(component, component);
    switch (what) {
        case 0: return p->active;
        case 1: return p->processing;
        case 2: return p->process_calls;
        case 3: return p->zero_sample_calls;
        case 4: return p->rate;
        case 5: return p->max_block;
        case 6: return p->gain_n;
        case 7: return p->handler != NULL;
        default: return -1;
    }
}
EXPORT void vst3_test_poke(void *component, int what) {
    plug *p = FROM(component, component);
    if (what == 0 && p->handler) { // the editor moves the gain to 0.75 (3x)
        p->handler->lpVtbl->beginEdit(p->handler, 1);
        p->ctrl_gain_n = 0.75;
        p->handler->lpVtbl->performEdit(p->handler, 1, 0.75);
        p->handler->lpVtbl->endEdit(p->handler, 1);
    }
    if (what == 1 && p->handler) { p->latency = 48; p->handler->lpVtbl->restartComponent(p->handler, Steinberg_Vst_RestartFlags_kLatencyChanged); }
    if (what == 2) p->emit_output = 1;
}
