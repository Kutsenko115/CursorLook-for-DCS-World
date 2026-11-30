<div align="center">

<img src="src/CursorLook.App/Assets/Logo.png" width="112" alt="CursorLook logo" />

# CursorLook

**A natural, cursor-driven cockpit camera for DCS World**

![version](https://img.shields.io/badge/version-0.3-blue)
![platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-lightgrey)
![dotnet](https://img.shields.io/badge/.NET-9-512BD4)
![language](https://img.shields.io/badge/UI-English%20%7C%20Русский-green)

[English](#english) · [Русский](#русский)

</div>

---

# English

## What is it — in plain words

You move the mouse, and the cockpit camera smoothly turns to look where you pointed.
The cursor doesn’t just hang on the screen — it **stays on the switch or gauge you pointed at**
and drifts to the centre of the screen together with it, as if it were part of the cockpit.

It feels like the flashlight in indie horror games: the light moves instantly, and the camera
gently catches up to keep it in the middle of the view. No head tracker, no extra keys — just the mouse.

| DCS with a modified Lua file | With CursorLook |
|:---:|:---:|
| <img src="docs/default.gif" width="100%" alt="DCS with a modified Lua file" /> | <img src="docs/cursorlook.gif" width="100%" alt="DCS with CursorLook" /> |
| The mouse moves the cursor and turns the camera at the same time, but the cursor lives on the screen, not in the cockpit — while the view turns, it slides past the switches | The cursor is attached to the cockpit: the view turns, and the cursor stays on the switch you pointed at, travelling to the centre together with it |

**What you get:**

- 🎯 **The cursor is glued to the cockpit.** Point at a switch, and it stays under the cursor while the view turns.
- 🧈 **Smooth, adjustable motion.** Follow speed, smoothness and a “free zone” in the centre — all with sliders.
- 🔍 **Zoom works.** Zoom in and out in the game as usual — the cursor stays on the same spot.
- 🪄 **One-button calibration.** Press a button, don’t touch the mouse for ~45 seconds — done.
- 🫁 **Living head.** Optional breathing, head tilt when looking aside, G-force pushing your head, shake on the runway and in buffet.
- 🖱️ **Click freely.** While a mouse button is held, the cursor is all yours — handy for turning knobs.
- 🌐 **English and Russian interface**, switchable on the fly.

## What you need

- Windows 10 or 11
- [DCS World](https://www.digitalcombatsimulator.com/)
- [opentrack](https://github.com/opentrack/opentrack) — CursorLook uses it to pass the camera position to DCS
- Tested on the **F/A-18C**. Other aircraft should work after calibration.

## Quick start

1. **opentrack** — create a separate profile:
   - Input: **UDP over network**, port **4242**
   - Filter: **None**
   - Output: **freetrack 2.0 Enhanced**
   - Mapping: **Yaw, Pitch, Roll** — straight line, **180 → 180**
   - Options → Centering method: **Disabled**
   - Press **Start**.
2. Run **`CursorLook.exe`**. Open **DCS & opentrack** → **Install hook into DCS**, then restart DCS.
3. In DCS, sit in the cockpit and turn on the clickable cursor (**LAlt+C**).
4. In CursorLook open **Calibration** → **Auto-calibrate**, switch to DCS and don’t touch the mouse for ~45 seconds.
5. Fly. 🙂

The **Overview → Readiness** list shows what is set up and what still needs attention.

<!-- GIF: auto-calibration — the camera turns by itself, then the result in the CursorLook window -->

**Default keys** (changeable in **Controls**):

| Key | Action |
|---|---|
| Scroll Lock | Turn on / off |
| Mouse side button “back” (hold) | Freeze the camera |
| Mouse side button “forward” | Recenter the camera |
| LMB / RMB / MMB (hold) | Free cursor — the camera eases to a stop |

---

## How it works — in detail

### The pipeline

```
mouse ──► Windows cursor ◄────────────────┐  small corrections
              │ read 500 times/s          │  (absolute mouse input)
              ▼                           │
        CursorLook engine ────────────────┘
              │ yaw / pitch / roll over UDP → 127.0.0.1:4242
              ▼
        opentrack (UDP input, no filter, 1:1 curves, freetrack output)
              ▼
           DCS World  ──► hook sends back: FOV, camera position, G-load, speed…
```

### Why the cursor doesn’t jump

The classic problem with “recentering” the cursor is that the program and your mouse fight over it,
so the cursor teleports back and forth. CursorLook never keeps its own “target position” for the cursor.
Every tick (500 Hz) it:

1. reads where the cursor actually is;
2. finds the cockpit point under it;
3. turns the camera a little towards that point;
4. computes where that same point is on screen now — and moves the cursor by **only that small difference**.

Your mouse movement and the correction simply add up. The motion of the camera — its acceleration,
smoothness and inertia — automatically carries over to the cursor.

### Camera model

- **Full perspective projection**, not “pixels per degree”: near the screen edges a degree covers
  more pixels than in the centre, and a linear approximation would make the cursor slide.
- **Head on a neck.** DCS rotates the head around a pivot, with the eye offset from it
  (for the F/A-18C: 5 cm forward, 10 cm up). When you look down, the eye moves, so nearby
  instruments shift on screen more than the horizon does. CursorLook models this and keeps a
  **depth map of the cockpit** — how far away each part of the panel is.
- **Zoom.** The hook reports the current field of view every frame; when it changes,
  the cursor is scaled from the screen centre together with the picture.
- **Roll** is part of the model too — needed for the head-tilt animation.

### Dynamics (what the sliders do)

| Setting | Meaning |
|---|---|
| Follow speed | How fast the camera catches up (at 4, it covers ~63% of the way in 0.25 s) |
| Smoothness | Soft start and stop. Mathematically capped so the camera **never overshoots** the cursor |
| Max camera speed | Limit for big mouse flicks |
| Free zone | Area around the centre where the cursor moves without turning the camera; beyond its edge the camera turns just enough to bring the cursor back to the border |
| Response curve | Small offsets turn slower, large ones faster |
| Lead | Compensates opentrack + frame latency |

### Auto-calibration

The program needs to know how DCS answers rotation: the scale of each axis, the field of view,
the default view tilt and the depth of the cockpit. Instead of asking you to click on things:

1. it turns the camera in small steps (right, down, down-left, down-right, up, tilt);
2. captures the screen after each step (the DCS crosshair is a hardware cursor and doesn’t appear in screenshots);
3. tracks ~10 high-contrast cockpit details per pass with sub-pixel template matching;
4. fits all parameters at once, including the distance to every tracked detail.

Typical result on the F/A-18C: error **below 0.5 px**.

### Moving the DCS cursor

DCS draws its own cursor and puts the Windows cursor back every frame, so `SetCursorPos` is reverted.
Relative mouse events pass through Windows pointer acceleration and are not precise.
CursorLook uses **absolute mouse input events** (`SendInput`), split into small steps — DCS accepts them exactly.

### Living head

Small motions on top of where you look, all compensated so the cursor stays on the switch:

- **Breathing and micro-motion** — slow breathing and a slight drift, fractions of a degree;
- **Tilt when looking aside** — up to ~7° when looking far to the side;
- **G-force** — the head as a weight on a spring: pressed down in turns, thrown back on acceleration, pushed sideways in a slip;
- **Shake** — taxiing, sudden G jolts, buffeting at high angles of attack.

<!-- GIF: living head in a hard turn / on the runway -->

## Troubleshooting

| Symptom | Fix |
|---|---|
| The crosshair doesn’t stay on the cockpit | opentrack: Filter must be **None**, curves straight **180 → 180**. Then re-run auto-calibration |
| The camera jerks when looking far up or down | opentrack: Options → Centering method → **Disabled** |
| Zoom breaks the alignment | Install the DCS hook and restart DCS; check “DCS hook” on the Overview |
| No head tilt | Re-run auto-calibration (it measures roll); opentrack Roll curve must be straight |
| Auto-calibration fails | Make sure the cockpit is visible, the aircraft is stationary and the mouse didn’t move |
| The cursor lags or runs ahead only on fast turns | Adjust **Lead** in Geometry |

Raw calibration data is kept in `autocal_tracks.txt` next to the program.

## Building from source

Requires the .NET 9 SDK.

```
dotnet test tests\CursorLook.Tests
dotnet publish src\CursorLook.App\CursorLook.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist
```

| Folder | Contents |
|---|---|
| `src/CursorLook.Core` | Math: projection, camera dynamics, engine, calibration solvers, head animator |
| `src/CursorLook.App` | WPF app: UI, Win32 platform layer, opentrack output, auto-calibration, simulator |
| `dcs/` | The DCS hook (`CursorLookHook.lua`) |
| `tests/` | xUnit tests |
| `tools/Spike` | Console diagnostics |

---
---

# Русский

## Что это — простыми словами

Вы двигаете мышь — и камера в кабине плавно поворачивается туда, куда вы указали.
Курсор при этом не висит на экране сам по себе: он **остаётся на той кнопке или приборе, на который
вы навели**, и вместе с ней приезжает в центр экрана — как будто он часть кабины.

Похоже на фонарик в инди-хоррорах: свет двигается сразу, а камера мягко догоняет его,
чтобы он оставался в центре. Без трекера головы и лишних клавиш — только мышь.

| DCS с изменённым Lua-файлом | С CursorLook |
|:---:|:---:|
| <img src="docs/default.gif" width="100%" alt="DCS с изменённым Lua-файлом" /> | <img src="docs/cursorlook.gif" width="100%" alt="DCS с CursorLook" /> |
| Мышь одновременно двигает курсор и поворачивает камеру, но курсор живёт на экране, а не в кабине — пока взгляд поворачивается, он проезжает мимо кнопок | Курсор прикреплён к кабине: взгляд поворачивается, а курсор остаётся на кнопке, на которую вы навели, и вместе с ней приходит в центр |

**Что вы получаете:**

- 🎯 **Курсор приклеен к кабине.** Навели на тумблер — он остаётся под курсором, пока камера поворачивается.
- 🧈 **Плавное, настраиваемое движение.** Скорость доворота, плавность и «свободная зона» в центре — ползунками.
- 🔍 **Зум работает.** Зумьте в игре как обычно — курсор остаётся на том же месте.
- 🪄 **Калибровка одной кнопкой.** Нажали и ~45 секунд не трогаете мышь — готово.
- 🫁 **Живая голова.** По желанию: дыхание, наклон головы при взгляде в сторону, перегрузка, тряска на полосе и на больших углах атаки.
- 🖱️ **Свободные клики.** Пока зажата кнопка мыши, курсор полностью ваш — удобно крутить ручки.
- 🌐 **Интерфейс на русском и английском**, переключается на лету.

## Что нужно

- Windows 10 или 11
- [DCS World](https://www.digitalcombatsimulator.com/)
- [opentrack](https://github.com/opentrack/opentrack) — через него CursorLook передаёт положение камеры в DCS
- Проверено на **F/A-18C**. Другие самолёты должны работать после калибровки.

## Быстрый старт

1. **opentrack** — создайте отдельный профиль:
   - Input: **UDP over network**, порт **4242**
   - Filter: **None**
   - Output: **freetrack 2.0 Enhanced**
   - Mapping: **Yaw, Pitch, Roll** — прямая линия, **180 → 180**
   - Options → Centering method: **Disabled**
   - Нажмите **Start**.
2. Запустите **`CursorLook.exe`**. Раздел **DCS и opentrack** → **Установить хук в DCS**, затем перезапустите DCS.
3. В DCS сядьте в кабину и включите кликабельный курсор (**LAlt+C**).
4. В CursorLook откройте **Калибровка** → **Автокалибровка**, переключитесь в DCS и ~45 секунд не трогайте мышь.
5. Летайте. 🙂

Список **Обзор → Готовность** показывает, что уже настроено, а что требует внимания.

<!-- GIF: автокалибровка — камера поворачивается сама, затем результат в окне CursorLook -->

**Клавиши по умолчанию** (меняются в разделе **Управление**):

| Клавиша | Действие |
|---|---|
| Scroll Lock | Включить / выключить |
| Боковая кнопка мыши «назад» (держать) | Камера стоит |
| Боковая кнопка мыши «вперёд» | Центрировать камеру |
| ЛКМ / ПКМ / СКМ (держать) | Свободный курсор — камера плавно останавливается |

---

## Как это работает — подробно

### Схема

```
мышь ──► курсор Windows ◄────────────────┐  малые поправки
              │ чтение 500 раз/с          │  (абсолютный ввод мыши)
              ▼                           │
        движок CursorLook ────────────────┘
              │ yaw / pitch / roll по UDP → 127.0.0.1:4242
              ▼
        opentrack (вход UDP, без фильтра, кривые 1:1, выход freetrack)
              ▼
           DCS World  ──► хук возвращает: FOV, положение камеры, перегрузку, скорость…
```

### Почему курсор не прыгает

Обычная беда «возврата курсора в центр» — программа и мышь спорят за курсор, и он телепортируется
туда-сюда. CursorLook никогда не хранит свою «целевую позицию» курсора. Каждый тик (500 Гц) он:

1. читает, где курсор находится на самом деле;
2. находит точку кабины под ним;
3. немного поворачивает камеру к этой точке;
4. считает, где та же точка оказалась на экране теперь, — и сдвигает курсор **только на эту малую разницу**.

Движение мыши и поправка просто складываются. Движение камеры — разгон, плавность, инерция —
автоматически переходит на курсор.

### Модель камеры

- **Полная перспективная проекция**, а не «пиксели на градус»: у краёв экрана на градус приходится
  больше пикселей, чем в центре, и линейное приближение заставило бы курсор сползать.
- **Голова на «шее».** DCS вращает голову вокруг точки вращения, а глаз смещён от неё
  (у F/A-18C — на 5 см вперёд и 10 см вверх). Когда смотришь вниз, глаз сдвигается, и близкие
  приборы смещаются на экране сильнее горизонта. CursorLook это учитывает и хранит
  **карту глубины кабины** — насколько далеко каждая часть панели.
- **Зум.** Хук каждый кадр сообщает текущее поле зрения; при его смене курсор масштабируется
  от центра экрана вместе с картинкой.
- **Крен** тоже есть в модели — он нужен для наклона головы.

### Динамика (что делают ползунки)

| Настройка | Смысл |
|---|---|
| Скорость доворота | Как быстро камера догоняет курсор (при 4 — ~63% пути за 0,25 с) |
| Плавность | Мягкий разгон и торможение. Ограничена так, что камера **никогда не проскакивает** курсор |
| Макс. скорость камеры | Ограничение при резком броске мыши |
| Свободная зона | Область вокруг центра, где курсор ходит, не трогая камеру; за её краем камера доворачивает ровно настолько, чтобы курсор вернулся на границу |
| Кривая отклика | Малые отклонения доворачиваются медленнее, большие — быстрее |
| Упреждение | Компенсирует задержку opentrack и кадра игры |

### Автокалибровка

Программе нужно знать, как DCS отвечает на повороты: масштаб каждой оси, поле зрения,
наклон вида по умолчанию и глубину кабины. Вместо того чтобы просить вас что-то кликать, она:

1. поворачивает камеру маленькими шагами (вправо, вниз, вниз-влево, вниз-вправо, вверх, наклон);
2. снимает экран после каждого шага (крестик DCS — аппаратный курсор, на снимки он не попадает);
3. отслеживает ~10 контрастных деталей кабины за проход с субпиксельной точностью;
4. подбирает все параметры сразу, включая расстояние до каждой детали.

Типичный результат на F/A-18C: погрешность **меньше 0,5 пикселя**.

### Как двигается курсор DCS

DCS рисует свой курсор и каждый кадр возвращает курсор Windows на место, поэтому `SetCursorPos` откатывается.
Относительные события мыши проходят через ускорение указателя Windows и неточны.
CursorLook использует **абсолютные события мыши** (`SendInput`), разбитые на мелкие шаги, — DCS принимает их точно.

### Живая голова

Небольшие движения поверх того, куда вы смотрите, — все учитываются, так что курсор остаётся на кнопке:

- **Дыхание и микродвижения** — медленный вдох-выдох и лёгкий дрейф, доли градуса;
- **Наклон при взгляде в сторону** — до ~7°, когда смотрите далеко вбок;
- **Перегрузка** — голова как груз на пружине: прижимает вниз в вираже, откидывает назад при разгоне, клонит вбок при скольжении;
- **Тряска** — рулёжка, резкие рывки перегрузки, тряска на больших углах атаки.

<!-- GIF: живая голова в крутом вираже / на полосе -->

## Если что-то не так

| Признак | Что сделать |
|---|---|
| Крестик не держится на кабине | opentrack: Filter — **None**, кривые прямые **180 → 180**. Затем повторить автокалибровку |
| Камеру дёргает при взгляде далеко вверх или вниз | opentrack: Options → Centering method → **Disabled** |
| Зум сбивает привязку | Установить хук DCS и перезапустить DCS; проверить строку «Хук DCS» на «Обзоре» |
| Голова не наклоняется | Повторить автокалибровку (она измеряет крен); кривая Roll в opentrack — прямая |
| Автокалибровка не удалась | Кабина должна быть видна, самолёт стоять, мышь не двигаться |
| Курсор отстаёт или обгоняет только на быстром довороте | Подстроить **Упреждение** в разделе «Геометрия» |

Сырые данные калибровки сохраняются в `autocal_tracks.txt` рядом с программой.

## Сборка из исходников

Нужен .NET 9 SDK.

```
dotnet test tests\CursorLook.Tests
dotnet publish src\CursorLook.App\CursorLook.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist
```

| Папка | Содержимое |
|---|---|
| `src/CursorLook.Core` | Математика: проекция, динамика камеры, движок, решатели калибровки, аниматор головы |
| `src/CursorLook.App` | Приложение WPF: интерфейс, работа с Windows, вывод в opentrack, автокалибровка, симулятор |
| `dcs/` | Хук DCS (`CursorLookHook.lua`) |
| `tests/` | Тесты xUnit |
| `tools/Spike` | Консольная диагностика |
