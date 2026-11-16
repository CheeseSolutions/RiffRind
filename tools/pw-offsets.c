/* Prints the libpipewire struct offsets and vtable slots that src/Fretbuzz.Audio.PipeWire/Pw.cs hard-codes
 * (Pw.Layout and the explicit struct layouts). Run after a PipeWire upgrade and compare.
 * Build: gcc $(pkg-config --cflags libpipewire-0.3) tools/pw-offsets.c -o /tmp/pw-offsets && /tmp/pw-offsets
 * (needs pipewire-devel / libpipewire-0.3-dev) */
#include <stdio.h>
#include <stddef.h>
#include <pipewire/pipewire.h>
#include <pipewire/filter.h>
#include <spa/node/io.h>
#include <spa/param/latency.h>

#define P(name, value) printf("%-28s %zu\n", name, (size_t)(value))
int main(void) {
    P("InterfaceFuncs", offsetof(struct spa_interface, cb.funcs));
    P("InterfaceData", offsetof(struct spa_interface, cb.data));
    P("HookSize", sizeof(struct spa_hook));
    P("CoreAddListener", offsetof(struct pw_core_methods, add_listener));
    P("CoreSync", offsetof(struct pw_core_methods, sync));
    P("CoreGetRegistry", offsetof(struct pw_core_methods, get_registry));
    P("CoreCreateObject", offsetof(struct pw_core_methods, create_object));
    P("CoreEventsSize", sizeof(struct pw_core_events));
    P("CoreEvents.done", offsetof(struct pw_core_events, done));
    P("CoreEvents.error", offsetof(struct pw_core_events, error));
    P("RegistryAddListener", offsetof(struct pw_registry_methods, add_listener));
    P("RegistryBind", offsetof(struct pw_registry_methods, bind));
    P("RegistryEventsSize", sizeof(struct pw_registry_events));
    P("RegistryEvents.global", offsetof(struct pw_registry_events, global));
    P("RegistryEvents.remove", offsetof(struct pw_registry_events, global_remove));
    P("PortAddListener", offsetof(struct pw_port_methods, add_listener));
    P("PortSubscribeParams", offsetof(struct pw_port_methods, subscribe_params));
    P("PortEventsSize", sizeof(struct pw_port_events));
    P("PortEvents.param", offsetof(struct pw_port_events, param));
    P("FilterEventsSize", sizeof(struct pw_filter_events));
    P("FilterEvents.state_changed", offsetof(struct pw_filter_events, state_changed));
    P("FilterEvents.process", offsetof(struct pw_filter_events, process));
    P("clock.nsec", offsetof(struct spa_io_clock, nsec));
    P("clock.rate", offsetof(struct spa_io_clock, rate));
    P("clock.position", offsetof(struct spa_io_clock, position));
    P("clock.duration", offsetof(struct spa_io_clock, duration));
    P("clock.delay", offsetof(struct spa_io_clock, delay));
    P("clock.rate_diff", offsetof(struct spa_io_clock, rate_diff));
    P("clock.next_nsec", offsetof(struct spa_io_clock, next_nsec));
    P("position.clock", offsetof(struct spa_io_position, clock));
    P("SPA_PARAM_Latency", SPA_PARAM_Latency);
    P("SPA_TYPE_OBJECT_ParamLatency", SPA_TYPE_OBJECT_ParamLatency);
    return 0;
}
