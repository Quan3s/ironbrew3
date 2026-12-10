namespace IronBrew2.Obfuscator.Macros
{
	/// <summary>
	/// Detects common executor hooks: sensitive globals replaced after startup,
	/// or already wrapped in Lua closures instead of their native C functions.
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
local hookedFunctions = {setfenv, getfenv, pcall, error, rawequal};
";
		}

		public static string GetGuard(string crashName)
		{
			return $@"
do
	if setfenv ~= hookedFunctions[1] or getfenv ~= hookedFunctions[2] or
	   pcall ~= hookedFunctions[3] or error ~= hookedFunctions[4] or
	   rawequal ~= hookedFunctions[5] then {crashName}(); end;
	if debug and debug.getinfo then
		for i = 1, #hookedFunctions do
			local info = debug.getinfo(hookedFunctions[i], ""S"");
			if info and info.what ~= ""C"" then {crashName}(); end;
		end;
	end;
end;
";
		}
	}
}
