# TSTerrainGenerator

> ⚠️ **Vibecoded Mod** — Built with AI in **Google Antigravity**. Open-source under the MIT License.  
> ⚠️ **Vibecoded мод** — навайбкожен с помощью ИИ в **Google Antigravity**. Открытый исходный код под лицензией MIT.

Standalone procedural terrain generator for **TaleSpire** (BepInEx 5) powered by Perlin noise, built-in `2×2` Medieval Fantasy tiles & props, and an interactive brush map editor.  
Автономный процедурный генератор ландшафта для **TaleSpire** (BepInEx 5) на базе шума Перлина, встроенных тайлов `2×2`, средневекового декора и интерактивной карты с кистями.

---

## English

### Features
- **Up to `512×512` Tiles & 11 Biomes**: Generate maps from `64×64` up to `512×512` tiles across *Meadows, Forest, Taiga (modular pines), Jungle, Desert, Snow, Swamp, Highlands, Volcanic, Ruins,* and *Aberration* with smooth multi-wave streaming.
- **Rivers, Lakes & Sea Coasts**: One-click hydrology presets (*River, River & Forks, Lakeland, Great Lake, Sea Coast*) with carved valleys, sandy beaches, 3D underwater beds, and aquatic props.
- **Medieval Roads & 3D Bridges**: A* pathfinding roads (`6` medieval materials) that smooth cuts/embankments, blend roadside flora, and automatically build wooden or stone 3D bridges over rivers and streams.
- **Interactive Brush Map Editor**: Zoom (`100%–1000%`), pan, and sculpt elevation, biomes, water, roads, and props directly on the preview map with `24`-step Undo/Redo.
- **Compass-Locked Placement & EN/RU UI**: Preview orientation (`N / S / W / E`) always matches TaleSpire's board compass regardless of camera angle. Includes a live **`🌐 EN | RU`** language switcher right in the header (English by default).

### Controls
- **`Insert`** (or the TaleSpire side-dock icon) — Open / close the **Terrain Generator** window (`Esc` closes active windows). You can rebind the hotkey in your mod manager's **Config editor**.
- **Map Editor**: **LMB** — paint, **RMB / MMB** — pan, **Scroll Wheel** — zoom, **`[` / `]`** — brush radius, **`Ctrl+Z` / `Ctrl+Y`** — Undo / Redo.

### Installation
- Install via **Gale** or **r2modman** directly from Thunderstore (or import the `.zip` from [GitHub Releases](https://github.com/G4ndja/TSTerrainGenerator/releases) as a local mod).

### Credits & License
Built-in modding flag (`AppStateManager.UsingCodeInjection`) and `"Installed Mods:"` login screen registration are adapted from [SetInjectionFlag](https://github.com/TaleSpire-Modding/SetInjectionFlag) (`Barry Coding`, `HolloFox`, MIT). Full notices: [THIRD-PARTY-NOTICES.md](https://github.com/G4ndja/TSTerrainGenerator/blob/main/THIRD-PARTY-NOTICES.md).  
Licensed under the **[MIT License](https://github.com/G4ndja/TSTerrainGenerator/blob/main/LICENSE)**.

---

## Русский

### Возможности
- **Карты до `512×512` тайлов и 11 биомов**: генерация от `64×64` до `512×512` тайлов (*Луга, Лес, Тайга с модульными елями, Джунгли, Пустыня, Снег, Болото, Скалы, Вулкан, Руины, Искажение*) с плавной поэтапной постройкой без фризов.
- **Реки, озёра и морской берег**: пресеты воды в 1 клик (*Река, Река и притоки, Озёрный край, Большое озеро, Морской берег*) с долинами, песчаными пляжами, 3D-дном и подводным декором.
- **Средневековые дороги и 3D-мосты**: A*-дороги (`6` материалов) с плавными выемками/насыпями, живыми обочинами и автоматической сборкой деревянных и каменных 3D-мостов через реки и ручьи.
- **Интерактивная карта-редактор с кистями**: зум (`100%–1000%`), перемещение и ручное рисование высот, биомов, воды, дорог и деталей с историей `Undo / Redo` на `24` шага.
- **Привязка к компасу и языки `EN / RU`**: стороны света предпросмотра строго совпадают с компасом доски TaleSpire независимо от поворота камеры. Переключатель языка **`🌐 EN | RU`** расположен прямо в шапке окна (по умолчанию выбран английский).

### Управление
- **`Insert`** (или иконка на боковой панели TaleSpire) — открыть / закрыть окно **Terrain Generator** (`Esc` закрывает окна). Клавишу можно переназначить во вкладке **Config editor** менеджера модов.
- **В редакторе карты**: **ЛКМ** — кисть, **ПКМ / СКМ** — перемещение, **Колесо мыши** — зум, **`[` / `]`** — радиус кисти, **`Ctrl+Z` / `Ctrl+Y`** — отмена / повтор.

### Установка
- Установите мод в один клик через **Gale** или **r2modman** из Thunderstore (либо импортируйте `.zip` из [GitHub Releases](https://github.com/G4ndja/TSTerrainGenerator/releases) как локальный мод).

### Благодарности и лицензия
Встроенная установка флага моддинга (`AppStateManager.UsingCodeInjection`) и отображение в списке `"Installed Mods:"` на экране входа реализованы по мотивам плагина [SetInjectionFlag](https://github.com/TaleSpire-Modding/SetInjectionFlag) (`Barry Coding`, `HolloFox`, MIT). Подробности: [THIRD-PARTY-NOTICES.md](https://github.com/G4ndja/TSTerrainGenerator/blob/main/THIRD-PARTY-NOTICES.md).  
Проект распространяется под лицензией **[MIT](https://github.com/G4ndja/TSTerrainGenerator/blob/main/LICENSE)**.
