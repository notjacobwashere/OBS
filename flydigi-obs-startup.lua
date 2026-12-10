local obs = obslua

function script_description()
    return "Starts the Flydigi OBS Link helper when OBS loads this scene collection."
end

function script_load()
    local ok, result = pcall(function()
        local ffi = require("ffi")
        ffi.cdef[[
            int __stdcall MultiByteToWideChar(unsigned int code_page, unsigned long flags,
                const char *input, int input_size, wchar_t *output, int output_size);
            intptr_t __stdcall ShellExecuteW(void *window, const wchar_t *operation,
                const wchar_t *file, const wchar_t *parameters, const wchar_t *directory, int show);
        ]]
        local shell = ffi.load("shell32")
        local folder = script_path():gsub("/", "\\")
        local kernel = ffi.load("kernel32")
        local function wide(value)
            local length = kernel.MultiByteToWideChar(65001, 0, value, -1, nil, 0)
            assert(length > 0, "Invalid UTF-8 path")
            local buffer = ffi.new("wchar_t[?]", length)
            assert(kernel.MultiByteToWideChar(65001, 0, value, -1, buffer, length) == length)
            return buffer
        end
        return tonumber(shell.ShellExecuteW(nil, nil, wide(folder .. "Flydigi OBS Link.exe"), nil, wide(folder), 0))
    end)
    if not ok or result <= 32 then
        obs.script_log(obs.LOG_WARNING, "Flydigi OBS Link launch failed: " .. tostring(result))
    else
        obs.script_log(obs.LOG_INFO, "Flydigi OBS Link launch requested.")
    end
end
