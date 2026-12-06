# TSTerrainGenerator

> ⚠️ **Vibecoded Mod** — Built with AI in Google Antigravity (MIT).  
> ⚠️ **Vibecoded мод** — создан с ИИ в Google Antigravity (MIT).

---

## English

Standalone procedural terrain generator and interactive brush map editor for **TaleSpire**.  
**Build complete battlemaps, valleys, coastlines, forests, medieval roads, and 3D bridges in seconds** — with **smooth, freeze-free streaming placement** even on massive `512×512` boards. Works great right out of the box with balanced defaults.

### Features
- **Up to `512×512` Maps & 11 Biomes**: Generate square or rectangular maps across *Meadows, Forest, Taiga (with custom multi-piece pines), Jungle, Desert, Snow, Swamp, Highlands, Volcanic, Ruins,* and *Aberration* with single, dual, or climate-blended biomes.
- **Rivers, Lakes & Sea Coasts**: One-click water presets (*River, River & Forks, Lakeland, Great Lake, Sea Coast*) that carve natural valleys, sandy beaches, stepped underwater beds, and subtle aquatic details.
- **Medieval Roads & 3D Bridges**: Automatic or hand-painted roads across 6 medieval materials with smooth hillside cuts, natural roadside flora, and wooden or stone 3D bridges built cleanly over water.
- **Interactive Brush Map Editor**: Zoom in up to `10×`, pan freely, and sculpt elevation, paint biomes, carve rivers/lakes, draw roads, or brush in props directly on the live map preview with 24-step Undo/Redo.
- **Compass-Locked & Board-Safe Placement**: Preview directions (`N / S / W / E`) always match TaleSpire's board compass regardless of camera angle, with automatic old-terrain cleanup and live board budget safeguards.
- **Clean EN / RU Menu**: Docked side panel + expandable map editor with instant **`🌐 EN | RU`** language switching right in the header (English by default) and saved preferences.

### Controls
- **`Insert`** (or the TaleSpire side-dock button) — Open / close the `TSTerrainGenerator` menu (`Esc` closes active windows). Rebindable via your mod manager's **Config editor**.
- **Map Editor** — **LMB** paints, **RMB / MMB** pans, **Scroll Wheel** zooms, **`[` / `]`** resizes the brush, and **`Ctrl+Z` / `Ctrl+Y`** undoes/redoes strokes.

### Installation
- Install via **Gale** or **r2modman** directly from Thunderstore, or import the `.zip` from [GitHub Releases](https://github.com/G4ndja/TSTerrainGenerator/releases) as a local mod.

---

## Русский

Автономный процедурный генератор ландшафта и интерактивный редактор карты с кистями для **TaleSpire**.  
**Создавайте готовые боевые карты, долины, морские побережья, леса, средневековые дороги и 3D-мосты за секунды** — с **плавной поэтапной постройкой без фризов** даже на огромных досках `512×512`. Работает сразу из коробки со сбалансированными настройками по умолчанию.

### Возможности
- **Карты до `512×512` и 11 биомов**: генерация квадратных и вытянутых карт (*Луга, Лес, Тайга с модульными елями, Джунгли, Пустыня, Снег, Болото, Скалы, Вулкан, Руины, Искажение*) с одиночным, парным или климатическим смешиванием.
- **Реки, озёра и морской берег**: пресеты воды в 1 клик (*Река, Река и притоки, Озёрный край, Большое озеро, Морской берег*) с естественными долинами, песчаными пляжами, 3D-дном и подводным декором.
- **Средневековые дороги и 3D-мосты**: автоматические и нарисованные дороги из 6 средневековых материалов с плавными выемками/насыпями, живыми обочинами и деревянными или каменными 3D-мостами над водой.
- **Интерактивная карта-редактор с кистями**: увеличение до `10×`, свободное перемещение и ручное рисование высот, биомов, рек/озёр, дорог и декора прямо по предпросмотру с историей Undo/Redo на 24 шага.
- **Привязка к компасу и безопасная постройка**: стороны света предпросмотра (`С / Ю / З / В`) всегда совпадают с компасом доски TaleSpire независимо от поворота камеры, с автоочисткой прошлого ландшафта и контролем лимита доски.
- **Удобный интерфейс `EN / RU`**: компактная боковая панель и расширяемый редактор карты с мгновенным переключателем **`🌐 EN | RU`** прямо в шапке окна (по умолчанию выбран английский) и сохранением настроек.

### Управление
- **`Insert`** (или кнопка на боковой панели TaleSpire) — открыть / закрыть меню `TSTerrainGenerator` (`Esc` закрывает окна). Клавишу можно переназначить в **Config editor** менеджера модов.
- **В редакторе карты** — **ЛКМ** рисует кистью, **ПКМ / СКМ** двигает карту, **Колесо мыши** меняет масштаб, **`[` / `]`** меняет радиус кисти, **`Ctrl+Z` / `Ctrl+Y`** отменяет/повторяет мазки.

### Установка
- Установите через **Gale** или **r2modman** из Thunderstore либо импортируйте `.zip` из [GitHub Releases](https://github.com/G4ndja/TSTerrainGenerator/releases) как локальный мод.

---

### Credits, Open-Source Algorithms & License
- **Modding Flag & Login Badge**: Adapted from [SetInjectionFlag](https://github.com/TaleSpire-Modding/SetInjectionFlag) (`Barry Coding`, `HolloFox`, MIT).
- **Procedural Noise & Routing**: Built on standard multi-octave gradient noise (Perlin fBm) and grid pathfinding algorithms.

Full legal notices: [THIRD-PARTY-NOTICES.md](https://github.com/G4ndja/TSTerrainGenerator/blob/main/THIRD-PARTY-NOTICES.md) · Licensed under the **[MIT License](https://github.com/G4ndja/TSTerrainGenerator/blob/main/LICENSE)**.
