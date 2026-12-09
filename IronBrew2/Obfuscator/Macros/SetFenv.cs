namespace IronBrew2.Obfuscator.Macros
{
	/// <summary>
	/// Guards the VM against having its environment swapped with setfenv after
	/// startup. The expected environment is captured once in the main chunk;
	/// every wrapped invocation verifies it is still the active one.
	/// </summary>
	public static class SetFenv
	{
		public static string GetCapture(string environmentName) =>
			$"local {environmentName} = GetFEnv();";

		public static string GetGuard(string environmentName, string crashName) =>
			$"if GetFEnv() ~= {environmentName} then {crashName}(); end;";
	}
}
