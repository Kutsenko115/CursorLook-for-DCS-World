namespace CursorLook.App;

/// <summary>Все строки интерфейса: ключ → (русский, английский).</summary>
public static class Strings
{
    private static readonly Dictionary<string, (string Ru, string En)> Map = new();

    private static void S(string key, string ru, string en) => Map[key] = (ru, en);

    public static string Get(string key, string lang) =>
        Map.TryGetValue(key, out var v) ? (lang == "ru" ? v.Ru : v.En) : "[" + key + "]";

    public static IEnumerable<string> Keys => Map.Keys;

    static Strings()
    {
        // ---------------- Общее ----------------
        S("App_Subtitle", "камера за курсором для DCS", "cursor-driven camera for DCS");
        S("App_Version", "CursorLook, версия 0.3", "CursorLook, version 0.3");
        S("App_Running", "CursorLook уже запущен.", "CursorLook is already running.");
        S("App_ErrorTitle", "CursorLook — ошибка", "CursorLook — error");
        S("App_Details", "\n\nПодробности: {0}", "\n\nDetails: {0}");
        S("Btn_Recenter", "Центрировать", "Recenter");
        S("Btn_Enable", "Включить", "Turn on");
        S("Btn_Disable", "Выключить", "Turn off");
        S("Btn_Cancel", "Отмена", "Cancel");
        S("Btn_Stop", "Стоп", "Stop");
        S("Btn_Apply", "Применить", "Apply");
        S("Btn_Discard", "Отбросить", "Discard");
        S("Err_Generic", "Ошибка: {0}", "Error: {0}");
        S("Unit_PerSec", "1/с", "1/s");
        S("Unit_DegPerSec", "°/с", "°/s");
        S("Unit_Ms", "мс", "ms");
        S("Unit_M", "м", "m");
        S("Unit_Hz", "Гц", "Hz");
        S("Unit_Px", "пикс", "px");
        S("Footer_Settings", "Настройки сохраняются автоматически: {0}", "Settings are saved automatically: {0}");
        S("Footer_SaveErr", "Не удалось сохранить настройки: {0}", "Could not save settings: {0}");

        // ---------------- Навигация ----------------
        S("Nav_Language", "Язык", "Language");
        S("Nav_Overview", "Обзор", "Overview");
        S("Nav_Motion", "Движение камеры", "Camera motion");
        S("Nav_Head", "Живая голова", "Living head");
        S("Nav_Calibration", "Калибровка", "Calibration");
        S("Nav_Geometry", "Геометрия", "Geometry");
        S("Nav_Controls", "Управление", "Controls");
        S("Nav_Setup", "DCS и opentrack", "DCS & opentrack");

        S("Page_Overview_T", "Обзор", "Overview");
        S("Page_Overview_S", "Состояние программы, готовность к полёту и что происходит прямо сейчас.",
            "Program status, readiness checklist and what is happening right now.");
        S("Page_Motion_T", "Движение камеры", "Camera motion");
        S("Page_Motion_S", "Курсор двигается сразу, камера плавно доворачивает, чтобы точка под курсором пришла в центр. Курсор при этом остаётся на той же точке кабины. Изменения применяются сразу.",
            "The cursor moves instantly; the camera smoothly turns so that the point under the cursor comes to the centre. The cursor stays on the same cockpit point. Changes apply immediately.");
        S("Page_Head_T", "Живая голова", "Living head");
        S("Page_Head_S", "Небольшие движения головы пилота поверх того, куда вы смотрите курсором. Курсор остаётся на кнопке — программа учитывает каждое такое движение.",
            "Subtle pilot head motion on top of where you look with the cursor. The cursor stays on the switch — every motion is compensated.");
        S("Page_Calibration_T", "Калибровка", "Calibration");
        S("Page_Calibration_S", "Чтобы курсор держался на кабине, программа измеряет, как камера DCS отвечает на повороты. Это делается один раз для самолёта.",
            "To keep the cursor glued to the cockpit, the program measures how the DCS camera responds to rotation. Done once per aircraft.");
        S("Page_Geometry_T", "Геометрия", "Geometry");
        S("Page_Geometry_S", "Параметры модели камеры. Обычно их выставляет автокалибровка — трогать вручную нужно редко.",
            "Camera model parameters. Usually set by auto-calibration — manual tweaking is rarely needed.");
        S("Page_Controls_T", "Управление", "Controls");
        S("Page_Controls_S", "Горячие клавиши, поведение мыши и профили настроек.",
            "Hotkeys, mouse behaviour and settings profiles.");
        S("Page_Setup_T", "DCS и opentrack", "DCS & opentrack");
        S("Page_Setup_S", "Что нужно настроить один раз, чтобы всё заработало.",
            "One-time setup to get everything working.");

        // ---------------- Состояния ----------------
        S("St_Off", "Выключен", "Off");
        S("St_Off_R", "Включить: {0} или кнопка справа.", "Turn on with {0} or the button on the right.");
        S("St_Wait", "Ожидание", "Waiting");
        S("St_Wait_NoFocus", "DCS не в фокусе. Переключитесь в окно игры.", "DCS is not focused. Switch to the game window.");
        S("St_Wait_NoDcs", "DCS не запущен.", "DCS is not running.");
        S("St_Active", "Активен", "Active");
        S("St_Active_R", "Камера следует за курсором.", "The camera follows the cursor.");
        S("St_Active_Sim", "Управление в окне симулятора.", "Controlling the simulator window.");
        S("St_Free", "Свободный курсор", "Free cursor");
        S("St_Free_R", "Зажата кнопка мыши: камера не следует за курсором, курсор не притягивается.",
            "Mouse button held: the camera does not follow and the cursor is not pulled to the centre.");
        S("St_Pause", "Пауза", "Paused");
        S("St_Frozen_R", "Зажата клавиша «камера стоит» (или кнопка мыши, если это включено).",
            "The “hold camera” key is pressed (or a mouse button, if enabled).");
        S("St_Recenter", "Центрирование", "Recentering");
        S("St_Recenter_R", "Камера возвращается вперёд.", "The camera is returning forward.");
        S("St_Outside_R", "Камера не в кабине ({0}).", "The camera is not in the cockpit ({0}).");
        S("St_OutsideDist_R", "Камера не в кабине (в {0:F0} м от самолёта).", "The camera is not in the cockpit ({0:F0} m from the aircraft).");
        S("St_CursorOut_R", "Курсор за пределами окна игры.", "The cursor is outside the game window.");
        S("St_Sway", "Тест-качание", "Sway test");
        S("St_Sway_R", "Курсор должен стоять на месте кабины. Стоп: {0}.", "The cursor should stay on the cockpit point. Stop: {0}.");
        S("St_Cal", "Калибровка", "Calibrating");
        S("Err_Engine", "Ошибка движка: {0}", "Engine error: {0}");
        S("Warn_Ot", "opentrack ({0}): {1}. Курсор не будет держаться на кабине — настройте профиль, как описано в разделе «DCS и opentrack».",
            "opentrack ({0}): {1}. The cursor won’t stay on the cockpit — set up the profile as described in the “DCS & opentrack” section.");

        // ---------------- Обзор ----------------
        S("Ov_Ready", "Готовность", "Readiness");
        S("Ov_Live", "Схема", "Live view");
        S("Ov_MapLegend", "Рамка — окно игры, зелёная точка — курсор, оранжевая линия — скорость камеры, пунктир — свободная зона.",
            "Frame — game window, green dot — cursor, orange line — camera speed, dashed — free zone.");
        S("Ov_Details", "Подробности", "Details");
        S("Ov_Keys", "Горячие клавиши", "Hotkeys");
        S("Ov_KeysFmt", "{0} — включить / выключить\n{1} — держать: камера стоит\n{2} — центрировать камеру\nЛКМ / ПКМ / СКМ — {3}",
            "{0} — turn on / off\n{1} — hold: camera stays\n{2} — recenter the camera\nLMB / RMB / MMB — {3}");
        S("Ov_MouseFree", "курсор свободен, пока кнопка зажата", "free cursor while held");
        S("Ov_MouseKeep", "камера продолжает следовать", "camera keeps following");
        S("Ov_MouseFreeze", "камера останавливается", "camera stops");

        S("Info_Target", "Цель", "Target");
        S("Info_Pose", "Камера (модель)", "Camera (model)");
        S("Info_Out", "В opentrack", "To opentrack");
        S("Info_Cursor", "Курсор от центра", "Cursor offset");
        S("Info_Hook", "Хук DCS", "DCS hook");
        S("Info_Engine", "Движок", "Engine");
        S("Info_TargetSim", "симулятор  {0}×{1}", "simulator  {0}×{1}");
        S("Info_TargetBg", "DCS запущен, не в фокусе", "DCS running, not focused");
        S("Info_None", "нет", "none");
        S("Info_SendErr", "  ошибка: {0}", "  error: {0}");
        S("Info_FovGame", "из игры {0:F1}°", "from game {0:F1}°");
        S("FovSrc_sim", "симулятор", "simulator");
        S("FovSrc_manual", "ручной", "manual");
        S("FovSrc_game", "из игры", "from game");
        S("Info_HookData", "данные идут: FOV {0}", "receiving: FOV {0}");
        S("Info_HookNoFov", "нет", "none");
        S("Info_HookCamDist", ", камера в {0:F1} м от самолёта", ", camera {0:F1} m from aircraft");
        S("Info_HookStopped", "данные перестали приходить", "data stopped coming");
        S("Info_HookNone", "нет данных", "no data");
        S("Info_EngineFmt", "{0,4:F0} Гц{1},  записей курсора {2,4:F0}/с", "{0,4:F0} Hz{1},  cursor writes {2,4:F0}/s");
        S("Info_TimerStd", " (обычный таймер)", " (standard timer)");

        S("Chk_Ot", "opentrack", "opentrack");
        S("Chk_Ot_Ok", "запущен, профиль {0} настроен правильно", "running, profile {0} is set up correctly");
        S("Chk_Ot_Bad", "профиль {0}: {1}", "profile {0}: {1}");
        S("Chk_Ot_Off", "не запущен — без него камера в DCS не двигается", "not running — the DCS camera won’t move without it");
        S("Chk_Dcs", "DCS World", "DCS World");
        S("Chk_Dcs_Focus", "запущен, окно в фокусе", "running, window focused");
        S("Chk_Dcs_Bg", "запущен, окно не в фокусе", "running, window not focused");
        S("Chk_Dcs_Off", "не запущен", "not running");
        S("Chk_Hook", "Хук DCS (зум и данные полёта)", "DCS hook (zoom and flight data)");
        S("Chk_Hook_Data", "работает, FOV {0:F1}°", "working, FOV {0:F1}°");
        S("Chk_Hook_Wait", "установлен, данных пока нет — нужна запущенная миссия (после установки перезапустите DCS)",
            "installed, no data yet — start a mission (restart DCS after installing)");
        S("Chk_Hook_Outdated", "устарел — установите заново и перезапустите DCS", "outdated — reinstall and restart DCS");
        S("Chk_Hook_None", "не установлен — зум будет сбивать привязку", "not installed — zooming will break the alignment");
        S("Chk_Cal", "Калибровка", "Calibration");
        S("Chk_Cal_Ok", "выполнена, карта глубины: {0} точек, крен откалиброван", "done, depth map: {0} points, roll calibrated");
        S("Chk_Cal_NoRoll", "выполнена (карта глубины: {0} точек), но без крена — повторите автокалибровку, чтобы голова наклонялась вбок", "done (depth map: {0} points) but without roll — rerun auto-calibration for sideways head tilt");
        S("Chk_Cal_Roll", ", крен", ", roll");
        S("Chk_Cal_No", "не выполнена — запустите автокалибровку", "not done — run auto-calibration");
        S("Chk_Smooth", "SmoothHead", "SmoothHead");
        S("Chk_Smooth_R", "запущен — закройте его, он конфликтует с CursorLook", "running — close it, it conflicts with CursorLook");
        S("Chk_Open", "Открыть", "Open");

        // ---------------- Движение ----------------
        S("Mv_FollowTitle", "Доворот камеры", "Camera follow");
        S("Mv_Speed", "Скорость доворота", "Follow speed");
        S("Mv_SpeedHint", "Больше — камера быстрее догоняет курсор. 4 — за 0.25 с проходит ~63% пути.",
            "Higher — the camera catches up faster. At 4 it covers ~63% of the way in 0.25 s.");
        S("Mv_Smooth", "Плавность", "Smoothness");
        S("Mv_SmoothHint", "Мягкий разгон и торможение камеры. 0 — резко. Никогда не даёт камере проскочить курсор.",
            "Soft acceleration and braking. 0 — sharp. Never lets the camera overshoot the cursor.");
        S("Mv_MaxSpeed", "Макс. скорость камеры", "Max camera speed");
        S("Mv_MaxSpeedHint", "Ограничение при резком броске мыши далеко в сторону.", "Limit for sudden large mouse flicks.");
        S("Mv_Curve", "Кривая отклика", "Response curve");
        S("Mv_CurveHint", "1 — линейно. Больше — небольшие смещения курсора доворачиваются медленнее, большие быстрее.",
            "1 — linear. Higher — small cursor offsets turn slower, large ones faster.");
        S("Mv_Vertical", "Множитель по вертикали", "Vertical multiplier");
        S("Mv_VerticalHint", "Скорость доворота вверх-вниз относительно горизонтали.", "Up/down follow speed relative to horizontal.");
        S("Mv_Tau", "Постоянная времени сглаживания: {0:F0} мс (ограничена 1/(4k), чтобы камера не проскакивала курсор).",
            "Smoothing time constant: {0:F0} ms (capped at 1/(4k) so the camera never overshoots).");
        S("Mv_TauOff", "Сглаживание выключено: скорость камеры сразу пропорциональна отклонению курсора.",
            "Smoothing off: camera speed is directly proportional to the cursor offset.");
        S("Mv_ZoneTitle", "Свободная зона", "Free zone");
        S("Mv_Zone", "Размер зоны", "Zone size");
        S("Mv_ZoneHint", "Область вокруг центра, где курсор ходит, не трогая камеру (% от половины высоты экрана). За её краем камера доворачивает, пока курсор не вернётся на границу. 0 — курсор всегда приходит точно в центр. Зона видна на схеме в «Обзоре».",
            "Area around the centre where the cursor moves without turning the camera (% of half the screen height). Beyond its edge the camera turns until the cursor is back on the border. 0 — the cursor always returns exactly to the centre. Shown on the Overview map.");
        S("Mv_ZoneOval", "Овал по форме экрана (шире по горизонтали), иначе круг", "Oval matching the screen shape (wider horizontally), otherwise a circle");

        // ---------------- Живая голова ----------------
        S("Hd_Enable", "Включить живую голову", "Enable living head");
        S("Hd_Idle", "Дыхание и микродвижения", "Breathing & micro-motion");
        S("Hd_IdleHint", "Медленный вдох-выдох и лёгкий дрейф головы. Доли градуса — заметно, но не мешает. 0 — выкл.",
            "Slow breathing and a slight head drift. Fractions of a degree — noticeable but not distracting. 0 — off.");
        S("Hd_Tilt", "Наклон при взгляде в сторону", "Tilt when looking aside");
        S("Hd_TiltHint", "Чем дальше смотрите вбок, тем сильнее наклоняется голова (до ~7° при 1×). Нужна калибровка крена.",
            "The further you look aside, the more the head tilts (up to ~7° at 1×). Requires roll calibration.");
        S("Hd_G", "Перегрузка", "G-force");
        S("Hd_GHint", "Голову прижимает вниз в вираже, откидывает назад при разгоне (катапульта, форсаж), клонит вбок при скольжении. Нужен хук DCS.",
            "The head is pushed down in turns, back on acceleration (catapult, afterburner), sideways in a slip. Requires the DCS hook.");
        S("Hd_Shake", "Тряска", "Shake");
        S("Hd_ShakeHint", "Рулёжка по земле, резкие рывки перегрузки, тряска на больших углах атаки. Нужен хук DCS.",
            "Taxiing, sudden G jolts, buffeting at high angles of attack. Requires the DCS hook.");
        S("Hd_Now", "Сейчас", "Right now");
        S("Hd_StatusOffset", "Смещение головы: yaw {0,6:F2}°  pitch {1,6:F2}°  крен {2,6:F2}°", "Head offset:  yaw {0,6:F2}°  pitch {1,6:F2}°  roll {2,6:F2}°");
        S("Hd_StatusTel", "Данные полёта:   перегрузка {0,5:F2} G (вперёд {1,5:F2}, вбок {2,5:F2}), скорость {3,5:F0} км/ч, угол атаки {4,5:F1}°{5}",
            "Flight data: load {0,5:F2} G (fwd {1,5:F2}, side {2,5:F2}), speed {3,5:F0} km/h, AoA {4,5:F1}°{5}");
        S("Hd_OnGround", ", на земле", ", on ground");
        S("Hd_StatusNoTel", "Данных полёта нет — перегрузка и тряска не работают (нужен обновлённый хук DCS и запущенная миссия).",
            "No flight data — G-force and shake are inactive (needs the updated DCS hook and a running mission).");
        S("Hd_RollOk", "Крен откалиброван (масштаб {0:F2}{1}).", "Roll is calibrated (scale {0:F2}{1}).");
        S("Hd_RollNo", "Крен не откалиброван — голова не наклоняется вбок. Запустите автокалибровку.",
            "Roll is not calibrated — the head won’t tilt sideways. Run auto-calibration.");
        S("Inverted", ", инверсия", ", inverted");

        // ---------------- Калибровка ----------------
        S("Cal_AutoTitle", "Автокалибровка", "Auto-calibration");
        S("Cal_AutoSteps",
            "1.  Сядьте в кабину. Самолёт стоит, лучше поставить игру на паузу (Pause).\n" +
            "2.  Нажмите «Автокалибровка» и переключитесь в окно DCS.\n" +
            "3.  Не трогайте мышь ~45 секунд: камера сама повернётся вправо, вниз, по сторонам, вверх и наклонится вбок.\n" +
            "     Короткий сигнал — съёмка началась, второй сигнал — закончилась.\n" +
            "Настройки и карта глубины кабины применятся сами.",
            "1.  Sit in the cockpit. The aircraft must be stationary; pausing the game (Pause) is best.\n" +
            "2.  Press “Auto-calibrate” and switch to the DCS window.\n" +
            "3.  Don’t touch the mouse for ~45 seconds: the camera will turn right, down, sideways, up and tilt.\n" +
            "     A short beep — capture started, a second beep — finished.\n" +
            "Settings and the cockpit depth map are applied automatically.");
        S("Cal_AutoBtn", "Автокалибровка", "Auto-calibrate");
        S("Cal_Revert", "Вернуть как было", "Revert");
        S("Cal_SwayTitle", "Тест-качание", "Sway test");
        S("Cal_SwayText", "Камера качается ±10° с компенсацией курсора. Наведите курсор на кнопку: он не должен с неё сползать. Работает, пока окно DCS (или симулятора) в фокусе.",
            "The camera sways ±10° with cursor compensation. Put the cursor on a switch: it must not slide off. Works while the DCS (or simulator) window is focused.");
        S("Cal_SwayYaw", "По горизонтали", "Horizontal");
        S("Cal_SwayPitch", "По вертикали", "Vertical");
        S("Cal_SwayHelp", "Сползает в сторону качания → уменьшите «Масштаб» на странице «Геометрия». Отстаёт → увеличьте. Точно в центре, но ошибка у краёв → неверен FOV.",
            "Slides in the sway direction → lower “Scale” on the Geometry page. Lags behind → raise it. Exact in the centre but off at the edges → FOV is wrong.");
        S("Cal_SimTitle", "Симулятор", "Simulator");
        S("Cal_SimText", "Окно с «виртуальной кабиной» для проверки без DCS. Работает с теми же настройками.",
            "A “virtual cockpit” window to test without DCS. Uses the same settings.");
        S("Cal_SimBtn", "Открыть симулятор", "Open simulator");
        S("Cal_ManualTitle", "Ручная калибровка «три клика» — если автоматическая не справилась", "Manual “three clicks” calibration — if auto-calibration fails");
        S("Cal_ManualStart", "Начать калибровку", "Start calibration");
        S("Cal_ResultTitle", "Результат калибровки", "Calibration result");
        S("Cal_ManualHelp",
            "Подбирает FOV и масштаб углов по вашим отметкам.\n" +
            "1. Нажмите «Начать калибровку» и переключитесь в DCS (кабина, кликабельный курсор).\n" +
            "2. Наведите курсор на чёткую точку кабины в правой трети экрана и нажмите {0}.\n" +
            "3. Камера повернётся сама — наведите курсор на ТУ ЖЕ точку и снова нажмите {0}. Ещё раз то же.\n" +
            "4. Затем то же по вертикали: точка в верхней части экрана, три отметки.\n" +
            "5. Вернитесь сюда и нажмите «Применить». Отмена — {1}.",
            "Fits FOV and angle scale from your marks.\n" +
            "1. Press “Start calibration” and switch to DCS (cockpit, clickable cursor).\n" +
            "2. Put the cursor on a distinct cockpit point in the right third of the screen and press {0}.\n" +
            "3. The camera turns by itself — put the cursor on the SAME point and press {0} again. Once more.\n" +
            "4. Then the same vertically: a point in the upper part of the screen, three marks.\n" +
            "5. Come back here and press “Apply”. Cancel — {1}.");

        S("Ac_Cancelled", "Автокалибровка отменена.", "Auto-calibration cancelled.");
        S("Ac_CancelledWhy", "Автокалибровка отменена: {0}.", "Auto-calibration cancelled: {0}.");
        S("Ac_Error", "Ошибка автокалибровки: {0}", "Auto-calibration error: {0}");
        S("Ac_Reverted", "Настройки возвращены к состоянию до автокалибровки.", "Settings reverted to the state before auto-calibration.");
        S("Ac_RYaw", "Горизонталь: поворот в игре = {0:F3} × модельного", "Horizontal: in-game rotation = {0:F3} × model");
        S("Ac_RPitch", "Вертикаль:   поворот в игре = {0:F3} × модельного", "Vertical:   in-game rotation = {0:F3} × model");
        S("Ac_RPitch0", "Наклон вида по умолчанию: {0:F1}°", "Default view tilt: {0:F1}°");
        S("Ac_RF", "f = {0:F0} пикс, погрешность {1:F2} пикс (без учёта «шеи» было бы {2:F2})", "f = {0:F0} px, error {1:F2} px (without the “neck” model it would be {2:F2})");
        S("Ac_RDepth", "Карта глубины: {0} точек кабины, {1} — снаружи (деталей {2}, точек {3})", "Depth map: {0} cockpit points, {1} outside (features {2}, samples {3})");
        S("Ac_RDist", "Расстояние до приборов: {0:F2}…{1:F2} м", "Distance to instruments: {0:F2}…{1:F2} m");
        S("Ac_RRollOk", "Крен: поворот в игре = {0:F3} × модельного (погрешность {1:F2} пикс)", "Roll: in-game rotation = {0:F3} × model (error {1:F2} px)");
        S("Ac_RRollNo", "Крен: не удалось — наклоны головы вбок будут выключены. Проверьте в opentrack кривую Roll (прямая 180 → 180).",
            "Roll: failed — sideways head tilts will be disabled. Check the Roll curve in opentrack (straight 180 → 180).");
        S("Ac_RTracks", "Отслежено деталей: {0}, точек: {1}", "Features tracked: {0}, samples: {1}");
        S("Ac_RFov", "FOV экрана: {0:F1}° по ширине", "Screen FOV: {0:F1}° horizontal");
        S("Ac_SimNote", "\nЭто прогон в симуляторе: ожидается ≈1.000, наклон 0, приборы ≈0.70 м. Настройки не меняются.",
            "\nThis is a simulator run: expect ≈1.000, tilt 0, instruments ≈0.70 m. Settings are not changed.");
        S("Ac_SimDone", "Автокалибровка в симуляторе завершена.", "Simulator auto-calibration finished.");
        S("Ac_FailModel", "Не удалось: движение камеры не сходится с моделью. Почти всегда причина в opentrack — фильтр должен быть None, кривые Yaw и Pitch прямые (180 → 180). Исправьте и повторите.",
            "Failed: camera motion doesn’t match the model. Almost always opentrack — the filter must be None and the Yaw/Pitch curves straight (180 → 180). Fix and retry.");
        S("Ac_FailTrack", "Не удалось найти детали кабины на экране. Убедитесь, что окно DCS ничем не закрыто, видна кабина, самолёт стоит, а мышь не двигалась, и повторите.",
            "Could not find cockpit details on screen. Make sure the DCS window is not covered, the cockpit is visible, the aircraft is stationary and the mouse didn’t move, then retry.");
        S("Ac_Done", "Готово, настройки применены. Проверьте «Тест-качанием» ниже.", "Done, settings applied. Check with the sway test below.");
        S("Ac_SwitchToDcs", "Переключитесь в окно DCS (кабина) и не трогайте мышь…", "Switch to the DCS window (cockpit) and don’t touch the mouse…");
        S("Ac_NoFocus", "Окно DCS так и не оказалось в фокусе — отменено.", "The DCS window never got focus — cancelled.");
        S("Ac_Osd", "CursorLook: автокалибровка — не трогайте мышь ~45 с (отмена: {0})", "CursorLook: auto-calibration — don’t touch the mouse for ~45 s (cancel: {0})");
        S("Ac_NoWindow", "Не удалось определить окно игры.", "Could not determine the game window.");
        S("Ac_SwRight", "Поворот вправо…", "Turning right…");
        S("Ac_SwDown", "Взгляд вниз…", "Looking down…");
        S("Ac_SwDownRight", "Вниз и вправо…", "Down and right…");
        S("Ac_SwDownLeft", "Вниз и влево…", "Down and left…");
        S("Ac_SwUp", "Взгляд вверх…", "Looking up…");
        S("Ac_SwRoll", "Наклон головы вбок…", "Head tilt…");
        S("Ac_Compute", "Расчёт…", "Computing…");
        S("Ac_CancelKey", "отменено клавишей", "cancelled by key");
        S("Ac_LostFocus", "окно игры потеряло фокус", "the game window lost focus");

        S("Axis_H", "Горизонталь", "Horizontal");
        S("Axis_V", "Вертикаль  ", "Vertical  ");
        S("Mc_Fail", "{0}: не получилось (погрешность {1:F1} пикс). Повторите, точнее наводя курсор.", "{0}: failed (error {1:F1} px). Retry, aiming more precisely.");
        S("Mc_Ok", "{0}: поворот в игре = {1:F3} × модельного, f = {2:F0} пикс, погрешность {3:F1} пикс", "{0}: in-game rotation = {1:F3} × model, f = {2:F0} px, error {3:F1} px");
        S("Mc_Scale", "      → масштаб {0:F3}{1}", "      → scale {0:F3}{1}");
        S("Mc_Fov", "FOV экрана: {0:F1}° по ширине, {1:F1}° по высоте", "Screen FOV: {0:F1}° horizontal, {1:F1}° vertical");
        S("Mc_GameFov", "Игра сообщала FOV {0:F1}° → это FOV по {1}", "The game reported FOV {0:F1}° → it is the {1} FOV");
        S("Mc_Width", "ширине", "horizontal");
        S("Mc_Height", "высоте", "vertical");
        S("Mc_SimNote", "\nЭто прогон в симуляторе: результат должен быть ≈1.000 и FOV = FOV симулятора. Не применяется.",
            "\nThis is a simulator run: expect ≈1.000 and FOV = simulator FOV. Not applied.");
        S("Mc_Applied", "Калибровка применена. Проверьте «Тест-качанием».", "Calibration applied. Check with the sway test.");

        // ---------------- Геометрия ----------------
        S("Geo_FovTitle", "Поле зрения (зум)", "Field of view (zoom)");
        S("Geo_UseGameFov", "Брать FOV из игры (хук DCS)", "Take FOV from the game (DCS hook)");
        S("Geo_GameFovNone", "Сейчас FOV из игры не приходит — используется ручное значение.", "No FOV from the game right now — the manual value is used.");
        S("Geo_GameFovNow", "Сейчас из игры приходит FOV {0:F2}°.", "The game currently reports FOV {0:F2}°.");
        S("Geo_ManualFov", "FOV вручную", "Manual FOV");
        S("Geo_ManualFovHint", "Используется, когда данные из игры не приходят. Зум в игре при этом собьёт привязку.",
            "Used when no data comes from the game. Zooming in game will then break the alignment.");
        S("Geo_FovAxis", "FOV из игры относится к", "Game FOV refers to");
        S("Geo_AxisW", "ширине экрана", "screen width");
        S("Geo_AxisH", "высоте экрана", "screen height");
        S("Geo_FocalScale", "Поправка фокуса", "Focal correction");
        S("Geo_FocalScaleHint", "Подбирается калибровкой. Больше — курсор смещается сильнее при повороте камеры.",
            "Set by calibration. Higher — the cursor moves more when the camera turns.");
        S("Geo_AnglesTitle", "Соответствие углов игре", "Angle mapping to the game");
        S("Geo_YawGain", "Масштаб по горизонтали", "Horizontal scale");
        S("Geo_InvYaw", "Инвертировать горизонталь", "Invert horizontal");
        S("Geo_PitchGain", "Масштаб по вертикали", "Vertical scale");
        S("Geo_InvPitch", "Инвертировать вертикаль", "Invert vertical");
        S("Geo_PitchOffset", "Наклон вида по умолчанию", "Default view tilt");
        S("Geo_PitchOffsetHint", "Насколько камера в игре смотрит вниз при нулевом pitch трекера (у F/A-18C −15.7°). Ставится калибровкой.",
            "How far the in-game camera looks down at zero tracker pitch (−15.7° for the F/A-18C). Set by calibration.");
        S("Geo_Lead", "Упреждение", "Lead");
        S("Geo_LeadHint", "Компенсирует задержку opentrack и кадра игры. Если при быстром довороте курсор отстаёт от кабины — увеличить, если обгоняет — уменьшить.",
            "Compensates opentrack and frame latency. If the cursor lags behind the cockpit on fast turns — increase; if it runs ahead — decrease.");
        S("Geo_HeadTitle", "Голова и глубина кабины", "Head and cockpit depth");
        S("Geo_HeadText", "DCS поворачивает голову вокруг «шеи», поэтому близкие приборы сдвигаются на экране сильнее далёких. Значения по умолчанию — из файла обзора F/A-18C. Расстояния до деталей кабины измеряет автокалибровка.",
            "DCS rotates the head around a “neck” point, so near instruments shift on screen more than distant objects. Defaults come from the F/A-18C view file. Distances to cockpit details are measured by auto-calibration.");
        S("Geo_EyeUp", "Глаз выше оси вращения", "Eye above pivot");
        S("Geo_EyeFwd", "Глаз впереди оси вращения", "Eye in front of pivot");
        S("Geo_DepthReset", "Сбросить карту глубины", "Reset depth map");
        S("Geo_DepthEmpty", "Карта глубины пуста — все детали считаются далёкими. Запустите автокалибровку.",
            "The depth map is empty — everything is treated as far away. Run auto-calibration.");
        S("Geo_DepthFmt", "Карта глубины: {0} точек кабины{1}, {2} снаружи.", "Depth map: {0} cockpit points{1}, {2} outside.");
        S("Geo_DepthRange", " ({0:F2}…{1:F2} м)", " ({0:F2}…{1:F2} m)");
        S("Geo_LimitsTitle", "Пределы обзора (в модели)", "View limits (model)");
        S("Geo_LimitYaw", "Влево / вправо", "Left / right");
        S("Geo_LimitUp", "Вверх", "Up");
        S("Geo_LimitDown", "Вниз", "Down");
        S("Geo_LimitHint", "Чуть уже, чем пределы игры: если игра упрётся раньше модели, курсор начнёт сползать.",
            "Slightly narrower than the game’s limits: if the game stops before the model, the cursor starts to slide.");

        // ---------------- Управление ----------------
        S("Ctl_KeysTitle", "Горячие клавиши", "Hotkeys");
        S("Ctl_KeysText", "Клавиши не отнимаются у игры. Можно назначить боковые кнопки мыши. Нажмите кнопку справа, затем нужную клавишу (Esc — отмена, Backspace — снять).",
            "Keys are not taken away from the game. Side mouse buttons can be used. Click the button on the right, then press a key (Esc — cancel, Backspace — clear).");
        S("Ctl_KeyToggle", "Включить / выключить (и отмена теста)", "Turn on / off (and cancel tests)");
        S("Ctl_KeyFreeze", "Держать — камера стоит", "Hold — camera stays");
        S("Ctl_KeyRecenter", "Центрировать камеру", "Recenter camera");
        S("Ctl_KeyMark", "Отметка в ручной калибровке", "Mark in manual calibration");
        S("Key_Press", "Нажмите клавишу…", "Press a key…");
        S("Ctl_BehaviorTitle", "Поведение", "Behaviour");
        S("Ctl_MouseMode", "Пока зажата ЛКМ / ПКМ / СКМ", "While LMB / RMB / MMB is held");
        S("Ctl_MouseFree", "Курсор свободен, камера плавно останавливается", "Free cursor, camera eases to a stop");
        S("Ctl_MouseKeep", "Ничего не менять — камера следует за курсором", "No change — camera keeps following");
        S("Ctl_MouseFreeze", "Камера сразу останавливается", "Camera stops immediately");
        S("Ctl_MouseHint", "«Курсор свободен»: программа не трогает курсор и не доворачивает камеру, пока кнопка зажата — удобно кликать и крутить ручки. Анимации головы продолжаются.",
            "“Free cursor”: while the button is held the program neither moves the cursor nor turns the camera — handy for clicking and turning knobs. Head animations continue.");
        S("Ctl_CursorMethod", "Как двигать курсор", "How to move the cursor");
        S("Ctl_MethodInput", "Событиями мыши (для DCS)", "Mouse input events (for DCS)");
        S("Ctl_MethodSetPos", "SetCursorPos (обычные окна)", "SetCursorPos (regular windows)");
        S("Ctl_MethodHint", "DCS рисует свой курсор и принимает только ввод мыши — SetCursorPos он откатывает. Для DCS нужен первый вариант.",
            "DCS draws its own cursor and accepts only mouse input — it reverts SetCursorPos. Use the first option for DCS.");
        S("Ctl_Confine", "Не выпускать курсор из окна DCS, пока программа активна", "Keep the cursor inside the DCS window while active");
        S("Ctl_PauseOutside", "Пауза, когда камера не в кабине (F2, F10 и т. п.; нужен хук DCS)", "Pause when the camera is outside the cockpit (F2, F10 etc.; needs the DCS hook)");
        S("Ctl_Osd", "Подсказки поверх игры", "On-screen hints over the game");
        S("Ctl_EnabledOnStart", "Включаться при запуске программы", "Turn on when the program starts");
        S("Ctl_TickRate", "Частота движка", "Engine rate");
        S("Ctl_TickRateHint", "500 достаточно. Выше — чуть плавнее курсор, чуть больше нагрузка на процессор.",
            "500 is enough. Higher — slightly smoother cursor, slightly more CPU load.");
        S("Ctl_ProfilesTitle", "Профили", "Profiles");
        S("Ctl_ProfilesText", "Текущие настройки сохраняются автоматически. Профили — именованные наборы, например под разные самолёты.",
            "Current settings are saved automatically. Profiles are named sets, e.g. for different aircraft.");
        S("Ctl_ProfileSave", "Сохранить профиль…", "Save profile…");
        S("Ctl_ProfileLoad", "Загрузить профиль…", "Load profile…");
        S("Ctl_ProfileReset", "Сбросить по умолчанию", "Reset to defaults");
        S("Prof_Filter", "Профиль CursorLook (*.json)|*.json", "CursorLook profile (*.json)|*.json");
        S("Prof_Saved", "Профиль сохранён: {0}", "Profile saved: {0}");
        S("Prof_Loaded", "Профиль загружен: {0}", "Profile loaded: {0}");
        S("Prof_LoadErr", "Не удалось прочитать профиль: {0}", "Could not read the profile: {0}");
        S("Prof_ResetQ", "Сбросить все настройки, включая калибровку?", "Reset all settings, including calibration?");

        // ---------------- DCS и opentrack ----------------
        S("Set_StatusTitle", "Состояние", "Status");
        S("Set_OtTitle", "1. Профиль opentrack", "1. opentrack profile");
        S("Set_OtSteps",
            "Создайте в opentrack отдельный профиль для CursorLook (или настройте текущий):\n" +
            "  •  Input — «UDP over network», порт 4242\n" +
            "  •  Filter — None (любой фильтр ломает привязку курсора)\n" +
            "  •  Output — «freetrack 2.0 Enhanced»\n" +
            "  •  Mapping — Yaw, Pitch и Roll: прямая линия, 180 → 180\n" +
            "  •  Options → Centering method — Disabled\n" +
            "Нажмите Start. Профиль для вебкамеры не трогайте. Одновременно с SmoothHead работать нельзя.",
            "Create a separate opentrack profile for CursorLook (or adjust the current one):\n" +
            "  •  Input — “UDP over network”, port 4242\n" +
            "  •  Filter — None (any filter breaks cursor alignment)\n" +
            "  •  Output — “freetrack 2.0 Enhanced”\n" +
            "  •  Mapping — Yaw, Pitch and Roll: straight line, 180 → 180\n" +
            "  •  Options → Centering method — Disabled\n" +
            "Press Start. Leave your webcam profile alone. Don’t run SmoothHead at the same time.");
        S("Set_OtAddress", "Адрес opentrack", "opentrack address");
        S("Set_Port", "порт", "port");
        S("Set_HookTitle", "2. Хук DCS", "2. DCS hook");
        S("Set_HookText", "Передаёт программе текущий зум, положение камеры и данные полёта (для живой головы). Кладёт файл CursorLookHook.lua в Saved Games\\DCS\\Scripts\\Hooks. После установки DCS нужно перезапустить.",
            "Sends the current zoom, camera position and flight data (for the living head) to the program. Puts CursorLookHook.lua into Saved Games\\DCS\\Scripts\\Hooks. Restart DCS after installing.");
        S("Set_HookInstall", "Установить хук в DCS", "Install hook into DCS");
        S("Set_HookRemove", "Удалить хук", "Remove hook");
        S("Set_FovPort", "Порт приёма данных", "Data port");
        S("Set_DcsTitle", "3. В DCS", "3. In DCS");
        S("Set_DcsSteps",
            "  •  Режим кликабельного курсора в кабине (не обзор мышью; переключается LAlt+C).\n" +
            "  •  Оси Head Tracker (TrackIR) без кривых и мёртвых зон.\n" +
            "  •  Оконный или «полноэкранный в окне» режим — поверх него показываются подсказки.",
            "  •  Clickable cockpit cursor mode (not mouse look; toggled with LAlt+C).\n" +
            "  •  Head Tracker (TrackIR) axes without curves or deadzones.\n" +
            "  •  Windowed or borderless mode — on-screen hints are drawn over it.");
        S("Set_St_OtOff", "opentrack:   не запущен — без него камера в DCS не двигается", "opentrack:   not running — the DCS camera won’t move without it");
        S("Set_St_OtOk", "opentrack:   запущен, профиль {0} — настроен правильно", "opentrack:   running, profile {0} — set up correctly");
        S("Set_St_OtBad", "opentrack:   профиль {0}: {1}", "opentrack:   profile {0}: {1}");
        S("Set_St_Smooth", "SmoothHead:  ЗАПУЩЕН — закройте его, он конфликтует с CursorLook", "SmoothHead:  RUNNING — close it, it conflicts with CursorLook");
        S("Set_St_NoDcsDir", "Папка DCS в «Сохранённых играх» не найдена", "DCS folder in “Saved Games” not found");
        S("Set_St_Hook", "Хук DCS:    {0} — {1}", "DCS hook:    {0} — {1}");
        S("Hook_NotInstalled", "не установлен", "not installed");
        S("Hook_Outdated", "устарел — нажмите «Установить» ещё раз", "outdated — press “Install” again");
        S("Hook_Installed", "установлен", "installed");
        S("Set_St_FovRx", "Приём данных: {0}", "Data input: {0}");
        S("Set_St_FovPort", "порт {0}, пакетов {1}", "port {0}, packets {1}");
        S("Hook_NoDir", "Не найдена папка DCS в «Сохранённых играх». Запустите DCS хотя бы раз.", "DCS folder in “Saved Games” not found. Run DCS at least once.");
        S("Hook_Continue", "\n\nПродолжить?", "\n\nContinue?");
        S("Hook_InstallTitle", "Установка хука в DCS", "Installing the DCS hook");
        S("Hook_InstalledMsg", "Хук установлен. Перезапустите DCS — хуки загружаются при старте игры.", "Hook installed. Restart DCS — hooks are loaded on game start.");
        S("Hook_InstallErr", "Ошибка установки: {0}", "Install error: {0}");
        S("Hook_RemoveQ", "Удалить хук CursorLookHook.lua из DCS?", "Remove CursorLookHook.lua from DCS?");
        S("Hook_Removed", "Хук удалён.", "Hook removed.");
        S("Hook_DescWrite", "Записать файл:\n   {0}", "Write file:\n   {0}");
        S("Hook_DescOld", "Убрать старую версию: Scripts\\CursorLook.lua и строку CursorLook в Export.lua (копия: Export.lua.cursorlook.bak).",
            "Remove the old version: Scripts\\CursorLook.lua and the CursorLook line in Export.lua (backup: Export.lua.cursorlook.bak).");
        S("Hook_DescRestart", "Хук загружается при запуске DCS — DCS нужно перезапустить.", "The hook loads when DCS starts — restart DCS.");
        S("Fov_PortBusy", "порт {0} занят: {1}", "port {0} is busy: {1}");

        S("Ot_Input", "вход (Input) не «UDP over network»", "Input is not “UDP over network”");
        S("Ot_Filter", "включён фильтр «{0}» — нужен None", "filter “{0}” is enabled — None is required");
        S("Ot_Curve", "кривая {0}: Max input {1}° вместо 180°", "{0} curve: Max input {1}° instead of 180°");
        S("Ot_Centering", "включено центрирование (Options → Centering method) — нужно Disabled, иначе при взгляде далеко вверх/вниз камеру дёргает",
            "centering is enabled (Options → Centering method) — must be Disabled, otherwise the camera jerks when looking far up/down");
        S("Ot_PitchOut", "кривая pitch: Max output {0}", "pitch curve: Max output {0}");

        // ---------------- Подсказки поверх игры (движок) ----------------
        S("Osd_On", "CursorLook: ВКЛ", "CursorLook: ON");
        S("Osd_Off", "CursorLook: ВЫКЛ", "CursorLook: OFF");
        S("Osd_SwayStopped", "Тест-качание остановлено", "Sway test stopped");
        S("Osd_Sway", "Тест-качание: курсор должен стоять на месте кабины. Стоп: {0}", "Sway test: the cursor should stay on the cockpit point. Stop: {0}");
        S("Osd_CalCancelled", "Калибровка отменена", "Calibration cancelled");
        S("Osd_CalDone", "Калибровка завершена — результат в окне CursorLook", "Calibration finished — see the CursorLook window");
        S("Osd_CalReturning", "Калибровка: камера возвращается в центр…", "Calibration: the camera is returning to centre…");
        S("Osd_CalYaw0", "Калибровка {0}/6: наведите курсор на чёткую точку кабины в ПРАВОЙ трети экрана и нажмите {1}",
            "Calibration {0}/6: put the cursor on a distinct cockpit point in the RIGHT third of the screen and press {1}");
        S("Osd_CalPitch0", "Калибровка {0}/6: наведите курсор на чёткую точку кабины в ВЕРХНЕЙ части экрана и нажмите {1}",
            "Calibration {0}/6: put the cursor on a distinct cockpit point in the UPPER part of the screen and press {1}");
        S("Osd_CalNext", "Калибровка {0}/6: камера повернулась. Наведите курсор на ТУ ЖЕ точку и нажмите {1}",
            "Calibration {0}/6: the camera turned. Put the cursor on the SAME point and press {1}");
        S("Osd_CancelHint", "   (отмена: {0})", "   (cancel: {0})");

        // ---------------- Клавиши ----------------
        S("Key_None", "нет", "none");
        S("Key_LMB", "ЛКМ", "LMB");
        S("Key_RMB", "ПКМ", "RMB");
        S("Key_MMB", "Колесо (нажатие)", "Wheel click");
        S("Key_X1", "Мышь: боковая назад", "Mouse: side back");
        S("Key_X2", "Мышь: боковая вперёд", "Mouse: side forward");
        S("Key_Space", "Пробел", "Space");

        // ---------------- Симулятор ----------------
        S("Sim_Title", "CursorLook — симулятор", "CursorLook — simulator");
        S("Sim_Delay", "Задержка игры", "Game delay");
        S("Sim_Help", "Окно ведёт себя как DCS: пока оно в фокусе и курсор над картинкой, камера доворачивает за курсором. Курсор должен стоять на точках сетки и деталях панели. FOV можно менять колесом мыши — это проверка зума. Задержка имитирует opentrack + кадр игры; её компенсирует «Упреждение».",
            "This window behaves like DCS: while it is focused and the cursor is over the picture, the camera follows the cursor. The cursor should stay on grid points and panel details. Change FOV with the mouse wheel to test zoom. Delay simulates opentrack + game frame latency; “Lead” compensates it.");
        S("Sim_Info", "задержка {0:F0} мс", "delay {0:F0} ms");
        S("Sim_B_Center", "ЦЕНТР", "CENTER");
        S("Sim_B_L", "ЛЕВ", "LEFT");
        S("Sim_B_R", "ПРАВ", "RIGHT");
        S("Sim_B_LP", "ЛП", "LP");
        S("Sim_B_RP", "ПП", "RP");
        S("Sim_B_LB", "ЛБ", "LB");
        S("Sim_B_RB", "ПБ", "RB");
        S("Sim_B_Down", "НИЗ", "DOWN");
    }
}
