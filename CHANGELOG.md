# Changelog

## v1.0.2

### English
- **Desert Biome:** Removed paved village floor tiles (`Desert stone floor 02`) from natural desert terrain and desert sea cliffs — natural desert now consists strictly of golden wind-rippled sand dunes and cohesive dry-earth hardpan islands.
- **Thunderstore Changelog Support:** Bundled `CHANGELOG.md` inside the release package so Thunderstore, Gale, and r2modman display version patch notes directly on the Changelog tab.

### Русский
- **Биом «Пустыня»:** удалён неуместный тайл брусчатки (`Desert stone floor 02`) из природной пустыни и пустынных морских обрывов — теперь пустыня состоит исключительно из золотых песчаных барханов и цельных островков сухой растрескавшейся земли.
- **Чейнджлоги на Thunderstore:** добавлен файл `CHANGELOG.md` в корень релизного архива, чтобы вкладка Changelog автоматически отображалась на Thunderstore и в Gale / r2modman.

---

## v1.0.1

### English
- **Desert Biome Overhaul:** Vast golden sand dunes now dominate the desert, cracked dry earth forms natural cohesive islands instead of speckled patches, and out-of-place `Desert floor 02` slabs were removed.
- **New Mod Icon & Refreshed Description:** Redesigned mod icon to match the dark-slate suite style alongside `TSCustomLut` and `TSDynamicWeatherEffects`, and updated GitHub/Thunderstore descriptions.
- **Water & Coastlines:** Fixed widest river setting (`width 4`), fixed coastlines and lakes on narrow rectangular boards, improved grading on long painted rivers and tributaries, and removed tropical palms and coral from cold/rocky coastlines.
- **Roads & Bridges:** Added smooth approach ramps at bridge entrances on flat plains, aligned wide stone bridge piers symmetrically, and respected the option to allow natural overgrowth on roads.
- **Map Editor & Performance:** Fixed 1-cell diagonal brush continuity, lowered Undo/Redo memory usage, preserved Redo on no-op clicks, preserved map zoom/pan when switching UI language, and sped up large-map generation.
- **Board Safety:** Improved Undo tracking strictly per generated terrain so undoing never touches unrelated GM builds, tightened render-slot safety checks, and added clean sector-load timeouts and unload teardown.

### Русский
- **Обновлённый биом «Пустыня»:** основным покрытием стали сплошные золотые песчаные барханы, сухая земля собирается в цельные островки без вкраплений в песок, удалены неуместные плиты `Desert floor 02`.
- **Новая иконка и описание:** обновлён дизайн иконки в едином стиле с `TSCustomLut` и `TSDynamicWeatherEffects`, переписаны описания для GitHub и Thunderstore.
- **Вода и побережья:** исправлена максимальная ширина рек (`4`), исправлены моря и озёра на узких прямоугольных картах, улучшены уклоны длинных ручных рек и притоков, убраны пальмы и кораллы со снежных, таёжных и скалистых побережий.
- **Дороги и мосты:** добавлены плавные съезды у входов на мосты на плоских равнинах, выровнены опоры широких каменных мостов, восстановлена настройка зарастания дорог.
- **Редактор карты и производительность:** исправлены разрывы диагональной узкой кисти, снижено потребление памяти Undo/Redo, сохраняется позиция карты при смене языка, ускорена генерация больших карт.
- **Надёжность работы с доской:** улучшен учёт `Undo` строго по созданным генератором секциям (не затрагивает чужие постройки GM), усилена защита лимита слотов рендера и добавлен таймаут загрузки дальних секторов.

---

## v1.0.0

### English
- Initial public release for TaleSpire with English/Russian in-game UI (English default + live `EN | RU` header toggle).
- 11 biomes (including dense Taiga with custom modular stacked conifers), rivers, lakes, sea coastlines, medieval roads, 3D bridges, biome props, and an interactive zoomable brush map editor.

### Русский
- Первый публичный релиз для TaleSpire с двуязычным интерфейсом (`EN | RU`, английский по умолчанию с живым переключателем в шапке).
- 11 биомов (включая густую тайгу с модульными составными соснами), реки, озёра, морские побережья, средневековые дороги, 3D-мосты, биомный декор и интерактивный редактор карты с кистями.
