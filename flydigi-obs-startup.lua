local obs = obslua

function script_description()
    return "Starts the Flydigi OBS Link helper when OBS loads this scene collection."
end

function script_load()
    local ok, result = pcall(function()
        local ffi = require("ffi")
        ffi.cdef[[
            intptr_t __stdcall ShellExecuteA(void *window, const char *operation,
                const char *file, const char *parameters, const char *directory, int show);
        ]]
        local shell = ffi.load("shell32")
        local folder = script_path():gsub("/", "\\")
        return tonumber(shell.ShellExecuteA(nil, "open", folder .. "Flydigi OBS Link.exe", nil, folder, 0))
    end)
    if not ok or result <= 32 then
        obs.script_log(obs.LOG_WARNING, "Flydigi OBS Link launch failed: " .. tostring(result))
    else
        obs.script_log(obs.LOG_INFO, "Flydigi OBS Link launch requested.")
    end
end
