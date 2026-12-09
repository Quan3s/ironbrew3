using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using IronBrew2.Extensions;
using IronBrew2.Obfuscator.Encryption;

namespace IronBrew2.Obfuscator
{
	/// <summary>
	/// Renames every local identifier in the generated VM source on each build.
	/// Globals, keywords and table fields (after '.' or ':') are left untouched,
	/// and string literals are skipped so embedded bytecode/key data is never
	/// modified.
	/// </summary>
	public static class VMNameMangler
	{
		private static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.Ordinal)
		{
			// Lua keywords
			"and", "break", "do", "else", "elseif", "end", "false", "for", "function", "if", "in",
			"local", "nil", "not", "or", "repeat", "return", "then", "true", "until", "while",
			// Globals the VM relies on
			"_G", "_ENV", "_VERSION", "arg", "assert", "bit", "bit32", "buffer", "collectgarbage",
			"coroutine", "debug", "dofile", "error", "getfenv", "getmetatable", "io", "ipairs",
			"load", "loadfile", "loadstring", "math", "module", "newproxy", "next", "os", "package",
			"pairs", "pcall", "print", "rawequal", "rawget", "rawset", "require", "select", "self",
			"setfenv", "setmetatable", "string", "table", "tonumber", "tostring", "type", "unpack",
			"utf8", "vector", "xpcall"
		};

		private static readonly Regex Identifier = new Regex(@"[A-Za-z_][A-Za-z0-9_]*", RegexOptions.Compiled);

		public static string Mangle(string source)
		{
			List<LuaStringToken> strings = LuaSourceScanner.FindStrings(source);

			HashSet<string> existing = new HashSet<string>(StringComparer.Ordinal);
			foreach (string segment in Segments(source, strings))
				foreach (Match match in Identifier.Matches(segment))
					existing.Add(match.Value);

			HashSet<string> used = new HashSet<string>(Reserved, StringComparer.Ordinal);
			used.UnionWith(existing);

			Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
			StringBuilder output = new StringBuilder(source.Length);

			int last = 0;
			foreach (LuaStringToken token in strings)
			{
				output.Append(Rename(source.Substring(last, token.Start - last), map, used));
				output.Append(source, token.Start, token.Length);
				last = token.Start + token.Length;
			}

			output.Append(Rename(source.Substring(last), map, used));
			return output.ToString();
		}

		private static IEnumerable<string> Segments(string source, List<LuaStringToken> strings)
		{
			int last = 0;
			foreach (LuaStringToken token in strings)
			{
				yield return source.Substring(last, token.Start - last);
				last = token.Start + token.Length;
			}

			yield return source.Substring(last);
		}

		private static string Rename(string segment, Dictionary<string, string> map, HashSet<string> used)
		{
			return Identifier.Replace(segment, match =>
			{
				string name = match.Value;

				int previous = match.Index - 1;
				while (previous >= 0 && char.IsWhiteSpace(segment[previous]))
					previous--;

				// Table field or method name. A single '.' is a field access;
				// '..' is concatenation and ':' is a method call.
				if (previous >= 0)
				{
					if (segment[previous] == ':')
						return name;

					if (segment[previous] == '.')
					{
						int beforeDot = previous - 1;
						while (beforeDot >= 0 && char.IsWhiteSpace(segment[beforeDot]))
							beforeDot--;

						if (beforeDot < 0 || segment[beforeDot] != '.')
							return name;
					}
				}

				// Part of a numeric literal such as 0x10 (no whitespace between).
				if (match.Index > 0)
				{
					char immediate = segment[match.Index - 1];
					if (char.IsLetterOrDigit(immediate) || immediate == '_')
						return name;
				}

				if (Reserved.Contains(name) || name.StartsWith("__", StringComparison.Ordinal))
					return name;

				if (!map.TryGetValue(name, out string replacement))
				{
					do
					{
						replacement = NameGenerator.Next();
					} while (used.Contains(replacement) || Reserved.Contains(replacement));

					used.Add(replacement);
					map[name] = replacement;
				}

				return replacement;
			});
		}
	}
}
