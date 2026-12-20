# Аудит 66 команд и переменных CS2

20.12.2026 · Windows x64 · 1.42.0.2 · SourceRevision 11349698

[Манифест сборки](https://raw.githubusercontent.com/SteamTracking/GameTracking-CS2/980913a311f4f425dc4fdd2f01571d135aa04472/game/csgo/steam.inf) совпал с локальным `game/csgo/steam.inf` по строкам. Использованы [команды](https://raw.githubusercontent.com/SteamTracking/GameTracking-CS2/980913a311f4f425dc4fdd2f01571d135aa04472/DumpSource2/commands.txt) и [переменные](https://raw.githubusercontent.com/SteamTracking/GameTracking-CS2/980913a311f4f425dc4fdd2f01571d135aa04472/DumpSource2/convars.txt) того же коммита. В таблице отражено значение из снимка дампа. Текущее значение в игре проверяйте запросом в консоли. Восстанавливать по таблице нельзя.

58 точных имён найдены в обоих источниках. 8 из выборки отсутствуют в обоих. Это целевая выборка из гайдов и диагностических команд. Строка в файле и флаг `release` сами по себе не доказывают доступность в матче или увеличение FPS. Пропуск может быть следствием других способов хранения строк. Параметры запуска с дефисом проверяются отдельно в [обзоре](COMMANDS.md).

## Как читать таблицу

- `cheat`, `developmentonly`, `defensive` — исключены из рекомендаций для матчей. `archive` означает возможность сохранения значения. Заранее зафиксируйте оригинал.
- `cl_interp` выводит значение. Указание числа в гайде не доказывает возможность его изменить. `rate`, `cl_cq_min_queue`, `cl_interp_ratio` и `cl_tickpacket_desired_queuelength` относятся к сетевым параметрам. Изменение поведения сети требует своей проверки.
- `cl_showfps 4` показывает счётчик и включает запись в файл. Для обычного мониторинга с уже включённой телеметрией этот режим лишний. `cl_showfps 3` выводит время сервера. `cl_ticktiming print` даёт диагностику таймингов. Метрики клика до появления изображения здесь нет.
- `vprof_lite_auto` и `cl_frametime_summary_report_detailed` стоит проверить при отсутствии отчёта. Внутренние `vprof_lite_start` и `vprof_lite_stop` не входят в конфиг. `sys_info` выводит сведения о машине, поэтому тоже исключена из файла для общего использования.
- Проверялось точное ASCII-имя с двумя границами NUL. В `game/bin/win64` проверены animationsystem, engine2, filesystem_stdio, inputsystem, materialsystem2, networksystem, panorama, particles, rendersystemdx11, rendersystemvulkan, scenesystem, schemasystem, soundsystem, tier0, vphysics2. В `game/csgo/bin/win64` проверены client и server. Модули не загружались для анализа. Столбец DLL содержит найденные совпадения.
- SHA-256 commands.txt — `8688FB33C6F043C4356B78CCBA00C09FEA37BDD183493A5B01F488A1158594AB`
- SHA-256 convars.txt — `F0C05B28FE4CACE1233A8D47BDAC82A6A35F1027416471DB975F77CDB6089BE5`

| Имя | Значение при снятии дампа и флаги | DLL |
|---|---|---|
| fps_max | 120 (archive release) | engine2, client |
| fps_max_ui | 0 (archive) | engine2, client |
| host_framerate | 0 (release) | engine2 |
| engine_no_focus_sleep | 20 (archive) | engine2 |
| r_low_latency | 1 (developmentonly defensive) | rendersystemdx11, rendersystemvulkan, client |
| engine_low_latency_sleep_after_client_tick | false (release) | engine2 |
| cl_showfps | 0 (clientdll release) | client |
| cl_hud_telemetry_frametime_show | 1 (clientdll archive release) | client |
| cl_frametime_summary_report_detailed | true (clientdll release) | client |
| vprof_lite_auto | true (release) | engine2, client, server |
| cl_ticktiming | (dontrecord release) | engine2 |
| sys_info | (release) | engine2 |
| cl_demo_predict | 1 (clientdll release) | client |
| playdemo | (release) | engine2 |
| timedemo | (release) | engine2, client |
| timedemo_start | "-1" (release) | engine2 |
| timedemo_end | "-1" (release) | engine2 |
| demo_gototick | (release) | engine2 |
| demo_info | (release) | engine2 |
| demo_pause | (release) | engine2 |
| demo_resume | (release) | engine2 |
| cl_allow_animated_avatars | true (clientdll archive release) | client |
| cl_hide_avatar_images | 0 (clientdll archive) | client |
| cl_teamcounter_playercount_instead_of_avatars | false (clientdll archive release) | client |
| ui_render_task_fps | 60 (clientdll release) | client |
| cl_ragdoll_limit | 20 (clientdll archive) | client |
| r_drawtracers_firstperson | true (clientdll archive release) | client |
| r_show_build_info | true (clientdll archive release) | client |
| r_player_visibility_mode | 1 (clientdll archive release) | client |
| cl_autohelp | true (clientdll archive userinfo) | client, server |
| violence_hblood | true (archive) | engine2, client, server |
| cl_draw_only_deathnotices | false (clientdll release) | client |
| cl_cq_min_queue | 0 (userinfo) | engine2, server |
| cl_tickpacket_desired_queuelength | 0 (min: 0, max: 5, userinfo) | engine2, client |
| cl_interp | (clientdll release) | client |
| cl_interp_ratio | 2 (min: 0, max: 19, clientdll userinfo) | client, server |
| rate | 80000 (archive userinfo) | engine2, client, server |
| mm_dedicated_search_maxping | 150 (min: 25, max: 350, archive) | client |
| cl_predict_body_shot_fx | false (clientdll archive release) | client |
| r_drawparticles | true (cheat menubar_item gameinfo_cannot_override) | particles |
| r_threaded_particles | true (developmentonly defensive) | animationsystem, particles, client |
| r_csgo_gpu_culling | true (developmentonly clientdll menubar_item defensive) | client |
| r_csgo_render_decals | true (clientdll cheat) | client |
| r_csgo_water_effects | true (clientdll cheat) | client |
| cl_disable_ragdolls | false (clientdll cheat) | client |
| mat_queue_mode | — | — |
| cl_forcepreload | — | — |
| r_dynamic | — | — |
| mat_disable_fancy_blending | — | — |
| r_eyegloss | — | — |
| cl_cmdrate | — | — |
| cl_updaterate | — | — |
| fps_max_menu | — | — |
| r_drawdecals | true (cheat) | engine2, client |
| r_shadows | true (cheat gameinfo_cannot_override) | scenesystem, client |
| r_particle_shadows | true (developmentonly clientdll defensive) | client |
| r_drawpanorama | true (cheat) | engine2 |
| r_csgo_cmaa_enable | false (developmentonly clientdll defensive) | client |
| cl_resetfps | (developmentonly clientdll defensive) | client |
| cl_printfps | (developmentonly clientdll defensive) | client |
| vprof_lite_start | (developmentonly defensive) | engine2 |
| vprof_lite_stop | (developmentonly defensive) | engine2 |
| vprof_lite_dump | (developmentonly defensive) | engine2 |
| engine_frametime_print_report | (developmentonly defensive) | engine2 |
| exec | (dontrecord release execute_immediately) | engine2 |
| echo | (server_can_execute) | engine2 |
