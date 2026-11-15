/* Verifies the hand-written offsets in PipeWire.cs. Build: gcc -I<pw-include> -I<spa-include> offsets.c */
#include <stdio.h>
#include <stddef.h>
#include <spa/node/io.h>
#include <pipewire/filter.h>
int main(void) {
    printf("nsec %zu rate %zu position %zu duration %zu delay %zu rate_diff %zu next_nsec %zu xrun %zu\n",
        offsetof(struct spa_io_clock, nsec), offsetof(struct spa_io_clock, rate),
        offsetof(struct spa_io_clock, position), offsetof(struct spa_io_clock, duration),
        offsetof(struct spa_io_clock, delay), offsetof(struct spa_io_clock, rate_diff),
        offsetof(struct spa_io_clock, next_nsec), offsetof(struct spa_io_clock, xrun));
    printf("events size %zu process %zu clock-in-position %zu\n", sizeof(struct pw_filter_events),
        offsetof(struct pw_filter_events, process), offsetof(struct spa_io_position, clock));
    return 0;
}
