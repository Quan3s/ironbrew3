namespace IronBrew2.Obfuscator.Macros
{
	/// <summary>
	/// Detects common executor/analyst hooks: sensitive globals replaced after
	/// startup, critical functions already wrapped in Lua closures, an active
	/// debug hook, or a hooked HTTP/loadstring pair used to trace payloads.
	///
	/// This can only raise the cost of hooking. An executor controls the
	/// environment and can always bypass a pure-Lua check, so this is not a
	/// hard security boundary.
	/// </summary>
	public static class AntiHook
	{
		public static string GetCapture()
		{
			return @"
local capturedEnvironment = GetFEnv();
local hookedFunctions = {
	{capturedEnvironment, ""setfenv"", setfenv},
	{capturedEnvironment, ""getfenv"", getfenv},
	{capturedEnvironment, ""pcall"", pcall},
	{capturedEnvironment, ""xpcall"", xpcall},
	{capturedEnvironment, ""error"", error},
	{capturedEnvironment, ""rawequal"", rawequal},
	{capturedEnvironment, ""rawget"", rawget},
	{capturedEnvironment, ""rawset"", rawset},
	{capturedEnvironment, ""loadstring"", loadstring},
	{capturedEnvironment, ""load"", load},
	{string, ""dump"", string.dump}
};
if debug then
	hookedFunctions[#hookedFunctions + 1] = {debug, ""getinfo"", debug.getinfo};
	hookedFunctions[#hookedFunctions + 1] = {debug, ""sethook"", debug.sethook};
	hookedFunctions[#hookedFunctions + 1] = {debug, ""gethook"", debug.gethook};
	hookedFunctions[#hookedFunctions + 1] = {debug, ""getupvalue"", debug.getupvalue};
	hookedFunctions[#hookedFunctions + 1] = {debug, ""setupvalue"", debug.setupvalue};
end;
if game then
	hookedFunctions[#hookedFunctions + 1] = {game, ""HttpGet"", game.HttpGet};
end;
";
		}

		public static string GetGuard(string crashName)
		{
			return $@"
do
	for i = 1, #hookedFunctions do
		local entry = hookedFunctions[i];
		local current = entry[1] and entry[1][entry[2]];
		if current ~= entry[3] then {crashName}(); end;
		if entry[3] and debug and debug.getinfo then
			local info = debug.getinfo(entry[3], ""S"");
			if info and info.what ~= ""C"" then {crashName}(); end;
		end;
	end;
	if debug and debug.gethook then
		local hook = debug.gethook();
		if hook then {crashName}(); end;
	end;
end;
";
		}
	}
}
