-- CursorLook hook (Saved Games\DCS\Scripts\Hooks\CursorLookHook.lua).
-- Каждый кадр симуляции отправляет в CursorLook (UDP 127.0.0.1:4243):
--   CL1 fov=<текущий FOV камеры, °> camdist=<расстояние камера–свой самолёт, м>
--       g=<Nx,Ny,Nz> ias=<м/с> agl=<м> aoa=<°>   (для анимаций головы)
-- Если источник недоступен, вместо значения передаётся причина: fe=<ошибка FOV>, de=<ошибка расстояния>.
-- Диагностика пишется в Saved Games\DCS\Logs\dcs.log (подсистема CURSORLOOK). Загружается при запуске DCS.

local CL = { host = "127.0.0.1", port = 4243, udp = nil, failed = false, diagDone = false, frames = 0 }

local function cl_log(msg)
    pcall(function() log.write("CURSORLOOK", log.INFO, msg) end)
end

local function short(v)
    local s = tostring(v)
    s = s:gsub("[%s]+", "_")
    if #s > 80 then s = s:sub(1, 80) end
    return s
end

local function cl_open()
    if CL.udp or CL.failed then return end
    local ok, err = pcall(function()
        local lfs = require("lfs")
        package.path  = package.path  .. ";" .. lfs.currentdir() .. "/LuaSocket/?.lua"
        package.cpath = package.cpath .. ";" .. lfs.currentdir() .. "/LuaSocket/?.dll"
        local socket = require("socket")
        local u = socket.udp()
        u:settimeout(0)
        u:setpeername(CL.host, CL.port)
        CL.udp = u
    end)
    if ok then
        cl_log("hook started, sending to " .. CL.host .. ":" .. CL.port)
    else
        CL.failed = true
        cl_log("socket init failed: " .. tostring(err))
    end
end

-- Один раз: что вообще доступно в этой среде.
local function cl_diag()
    CL.diagDone = true
    local names = {}
    pcall(function()
        for k, v in pairs(DCS) do
            local lk = string.lower(tostring(k))
            if lk:find("fov") or lk:find("view") or lk:find("camera") or lk:find("zoom") then
                names[#names + 1] = tostring(k) .. "(" .. type(v) .. ")"
            end
        end
    end)
    cl_log("DCS.* fov/view/camera: " .. (#names > 0 and table.concat(names, ", ") or "ничего"))
    cl_log("type(DCS.getCurrentFOV) = " .. type(DCS and DCS.getCurrentFOV))
    local ok, a, b = pcall(function() return DCS.getCurrentFOV() end)
    cl_log("DCS.getCurrentFOV() -> ok=" .. tostring(ok) .. " a=" .. tostring(a) .. " (" .. type(a) .. ") b=" .. tostring(b))
    cl_log("type(Export) = " .. type(Export) .. ", type(Export.LoGetCameraPosition) = " ..
        tostring(type(Export) == "table" and type(Export.LoGetCameraPosition) or "-") ..
        ", type(Export.LoGetSelfData) = " .. tostring(type(Export) == "table" and type(Export.LoGetSelfData) or "-"))
    local ok2, cam = pcall(function() return Export.LoGetCameraPosition() end)
    cl_log("Export.LoGetCameraPosition() -> ok=" .. tostring(ok2) .. " " .. (type(cam) == "table" and cam.p and
        string.format("p=%.1f,%.1f,%.1f", cam.p.x, cam.p.y, cam.p.z) or tostring(cam)))
end

local function cl_frame()
    CL.frames = CL.frames + 1
    if not CL.udp then cl_open() end
    if not CL.udp then return end
    -- Диагностика — на 60-м кадре (к этому моменту миссия уже идёт).
    if not CL.diagDone and CL.frames >= 60 then pcall(cl_diag) end

    local parts = { "CL1" }

    local okF, fov = pcall(function() return DCS.getCurrentFOV() end)
    if okF and type(fov) == "number" then
        parts[#parts + 1] = string.format("fov=%.4f", fov)
    else
        parts[#parts + 1] = "fe=" .. short(okF and ("type_" .. type(fov)) or fov)
    end

    local okD, dist = pcall(function()
        local cam = Export.LoGetCameraPosition()
        local me = Export.LoGetSelfData()
        if cam and cam.p and me and me.Position then
            local dx = cam.p.x - me.Position.x
            local dy = cam.p.y - me.Position.y
            local dz = cam.p.z - me.Position.z
            return math.sqrt(dx * dx + dy * dy + dz * dz)
        end
        return nil
    end)
    if okD and type(dist) == "number" then
        parts[#parts + 1] = string.format("camdist=%.2f", dist)
    else
        parts[#parts + 1] = "de=" .. short(okD and "нет_данных" or dist)
    end

    -- Данные полёта для «живой головы»: перегрузка (G), приборная скорость (м/с), высота над землёй (м), угол атаки (°).
    pcall(function()
        local a = Export.LoGetAccelerationUnits()
        if type(a) == "table" and a.x and a.y and a.z then
            parts[#parts + 1] = string.format("g=%.3f,%.3f,%.3f", a.x, a.y, a.z)
        end
        local ias = Export.LoGetIndicatedAirSpeed()
        if type(ias) == "number" then parts[#parts + 1] = string.format("ias=%.1f", ias) end
        local agl = Export.LoGetAltitudeAboveGroundLevel()
        if type(agl) == "number" then parts[#parts + 1] = string.format("agl=%.1f", agl) end
        local aoa = Export.LoGetAngleOfAttack()
        if type(aoa) == "number" then parts[#parts + 1] = string.format("aoa=%.2f", aoa * 57.29578) end
    end)

    CL.udp:send(table.concat(parts, " "))
end

local function cl_stop()
    pcall(function()
        if CL.udp then CL.udp:close() end
    end)
    CL.udp = nil
    CL.diagDone = false
    CL.frames = 0
end

DCS.setUserCallbacks({
    onSimulationFrame = function() pcall(cl_frame) end,
    onSimulationStop = cl_stop,
})
