using IronBrew2.Extensions;

namespace IronBrew2.Obfuscator.Macros
{
	/// <summary>
	/// Generates the crash routine used by the anti-tamper checks. The body is
	/// picked at random from several variants that all raise a natural-looking
	/// Lua runtime error, so a patched VM fails the same way a buggy script
	/// would instead of exposing an explicit "tamper detected" message.
	/// </summary>
	public static class Crash
	{
		public static string GenerateName() =>
			NameGenerator.Next("_");

		public static string GetCode(string name)
		{
			switch (RandomSource.Next(4))
			{
				case 0:
					return $"local function {name}() local a = nil; return a.b end;";
				case 1:
					return $"local function {name}() local a = nil; a() end;";
				case 2:
					return $"local function {name}() local a = {{}}; return a.b.c end;";
				default:
					return $"local function {name}() local a = 1; a = a .. {{}} end;";
			}
		}
	}
}
