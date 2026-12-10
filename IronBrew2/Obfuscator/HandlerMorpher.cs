using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using IronBrew2.Extensions;

namespace IronBrew2.Obfuscator
{
	/// <summary>
	/// Per-build transformations applied to VM handler bodies. The goal is to
	/// break the one-to-one match between a handler's source text and the
	/// upstream open-source IronBrew2 templates: locals are renamed, numeric
	/// literals are expanded, and an always-false branch with dead code is
	/// injected before the real body.
	/// </summary>
	public static class HandlerMorpher
	{
		private static readonly HashSet<string> Keywords = new HashSet<string>
		{
			"and", "break", "do", "else", "elseif", "end", "false", "for", "function",
			"if", "in", "local", "nil", "not", "or", "repeat", "return", "then",
			"true", "until", "while"
		};

		private static readonly Regex LocalDecl = new Regex(@"\blocal\s+([^;=\n]+)", RegexOptions.Compiled);
		private static readonly Regex ForDecl = new Regex(@"\bfor\s+([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);
		private static readonly Regex Number = new Regex(@"(?<![\w.\\])(\d+)(?![\w.])", RegexOptions.Compiled);

		public static string Morph(string code)
		{
			if (string.IsNullOrEmpty(code))
				return code;

			code = RenameLocals(code);
			code = AddDeadBranch(code);
			code = ExpandNumbers(code);

			if (RandomSource.Next(2) == 0)
				code = "do\n" + code + "\nend;";

			return code;
		}

		private static string RenameLocals(string code)
		{
			List<string> names = new List<string>();
			HashSet<string> seen = new HashSet<string>();

			void AddName(string name)
			{
				if (IsIdentifier(name) && !Keywords.Contains(name) && seen.Add(name))
					names.Add(name);
			}

			foreach (Match m in LocalDecl.Matches(code))
				foreach (string part in m.Groups[1].Value.Split(','))
					AddName(part.Trim());

			foreach (Match m in ForDecl.Matches(code))
				AddName(m.Groups[1].Value);

			if (names.Count == 0)
				return code;

			Dictionary<string, string> map = new Dictionary<string, string>();
			HashSet<string> used = new HashSet<string>(names);

			foreach (string name in names)
			{
				string replacement;
				do
				{
					replacement = NameGenerator.Next();
				} while (used.Contains(replacement) || Keywords.Contains(replacement));

				used.Add(replacement);
				map[name] = replacement;
			}

			foreach (string name in names)
				code = Regex.Replace(code, $@"\b{Regex.Escape(name)}\b", map[name]);

			return code;
		}

		private static string AddDeadBranch(string code)
		{
			int a = RandomSource.Next(2, 10);
			int b = RandomSource.Next(2, 10);
			int c = RandomSource.Next(2, 10);
			int actual = (a * b) % c;
			int fake = (actual + 1) % c;

			string junk = "_" + NameGenerator.Next();
			int value = RandomSource.Next(1, 100);
			int delta = RandomSource.Next(1, 100);

			return $"if (({a} * {b}) % {c} == {fake}) then local {junk} = {value}; {junk} = {junk} - {delta}; end;\n" + code;
		}

		private static string ExpandNumbers(string code)
		{
			return Number.Replace(code, m =>
			{
				if (!int.TryParse(m.Value, out int value) || value > 1000)
					return m.Value;

				int k = RandomSource.Next(2, 10);
				return $"({value} + {k} - {k})";
			});
		}

		private static bool IsIdentifier(string value) =>
			!string.IsNullOrEmpty(value) &&
			(char.IsLetter(value[0]) || value[0] == '_') &&
			value.All(ch => char.IsLetterOrDigit(ch) || ch == '_');
	}
}
