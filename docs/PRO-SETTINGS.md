# Какие настройки выбирают профессиональные игроки CS2

Снимок 12 открытых профилей ProSettings.net на 20.12.2026. Каждое имя ведёт на страницу с исходными полями Video Settings. Это целевая выборка, по ней нельзя оценить частоты для всех игроков или доказать прирост FPS. Страницы обновляются и могут отставать от последних матчей.

| Игрок | Разрешение | MSAA | Качество теней | Динамические | Модели и текстуры | Шейдеры | Частицы | Фильтрация | Лимит FPS |
|---|---|---|---|---|---|---|---|---|---|
| [donk](https://prosettings.net/players/donk/) | 1280x960 | 8x MSAA | High | All | Low | Low | Low | Bilinear | 600 |
| [ZywOo](https://prosettings.net/players/zywoo/) | 1024x768 | 4x MSAA | High | All | High | High | High | Anisotropic 4x | 400 |
| [m0NESY](https://prosettings.net/players/m0nesy/) | 1280x960 | 8x MSAA | High | All | Low | Low | Low | Bilinear | 999 |
| [ropz](https://prosettings.net/players/ropz/) | 1920x1080 | 2x MSAA | Low | All | Low | Low | Low | Bilinear | 999 |
| [NiKo](https://prosettings.net/players/niko/) | 1280x960 | 8x MSAA | High | All | Low | Low | Low | Trilinear | 400 |
| [b1t](https://prosettings.net/players/b1t/) | 1280x960 | 8x MSAA | High | All | Low | Low | Low | Bilinear | 400 |
| [s1mple](https://prosettings.net/players/s1mple/) | 1280x960 | 8x MSAA | High | All | Low | Low | Low | Bilinear | 0 |
| [sh1ro](https://prosettings.net/players/sh1ro/) | 1152x864 | 4x MSAA | High | All | High | High | High | Anisotropic 2x | 500 |
| [XANTARES](https://prosettings.net/players/xantares/) | 1024x768 | 4x MSAA | Low | All | Low | Low | Low | Anisotropic 4x | 600 |
| [frozen](https://prosettings.net/players/frozen/) | 1280x960 | 4x MSAA | High | All | Medium | Low | Low | Anisotropic 4x | 0 |
| [flameZ](https://prosettings.net/players/flamez/) | 1280x960 | 4x MSAA | High | All | Low | Low | Low | Bilinear | 505 |
| [apEX](https://prosettings.net/players/apex/) | 1280x960 | 4x MSAA | High | All | High | High | High | Anisotropic 2x | 400 |

Все 12 выбрали динамические тени All. Глобальное качество High у 10 из 12, Low у двух. High и Very High — разные уровни. В этой выборке нет Very High. Модели и текстуры High у троих, Medium у одного, Low у восьми. MSAA включено у всех, 8× у пяти, 4× у шести, 2× у одного. FSR выключен у всех 12. Лимит 0 означает отсутствие игрового ограничения.

[Руководство ProSettings](https://prosettings.net/guides/cs2-options/) отдельно описывает два переключателя. Глобальное качество влияет на детализацию теней. Динамические тени All сохраняют тени от искусственных источников света. При Sun Only можно потерять видимую подсказку о сопернике в помещении. Сам гайд допускает Low для глобального качества, хотя большинство выбранных профилей используют High.

## Применение в FramePilot 0.7

«Макс. детали» сохраняет видимость теней и повышает детализацию. Уровень глобальных теней Very High выше, чем High в десяти профилях. Динамические тени All, максимальная детализация моделей, текстур, шейдеров и частиц, анизотропная фильтрация 16×. Разрешение, частота, масштабирование и MSAA остаются в исходном состоянии. Подходящий ориентир по высокой детализации — ZywOo, sh1ro или apEX. Их низкое разрешение и пропорции не копируются.

«Как в игре» оставляет качество на усмотрение игрока. «Макс. FPS» требует отдельного выбора. Реальные тесты влияния графики собраны в [исследовании](FPS-RESEARCH.md).
