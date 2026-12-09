using System.Collections.Generic;
using System.Text;

namespace IronBrew2.Obfuscator.Encryption
{
	public class LuaStringToken
	{
		public int Start;
		public int Length;
		public string RawContent;
		public bool IsQuoted;
	}

	/// <summary>
	/// Lexer-lite that finds string literals in Lua source while skipping
	/// comments. Handles quoted strings with escapes and long bracket strings.
	/// </summary>
	public static class LuaSourceScanner
	{
		public static List<LuaStringToken> FindStrings(string source)
		{
			List<LuaStringToken> tokens = new List<LuaStringToken>();
			int i = 0;

			while (i < source.Length)
			{
				char c = source[i];

				if (c == '-' && i + 1 < source.Length && source[i + 1] == '-')
				{
					i += 2;

					int eq = CountEquals(source, i + 1);
					if (i < source.Length && source[i] == '[' &&
					    i + 1 + eq < source.Length && source[i + 1 + eq] == '[')
					{
						int end = FindLongBracketEnd(source, i, eq);
						i = end < 0 ? source.Length : end;
						continue;
					}

					while (i < source.Length && source[i] != '\n')
						i++;
					continue;
				}

				if (c == '\'' || c == '"')
				{
					int start = i;
					i++;
					while (i < source.Length)
					{
						if (source[i] == '\\')
						{
							i += 2;
							continue;
						}

						if (source[i] == c)
						{
							i++;
							break;
						}

						i++;
					}

					tokens.Add(new LuaStringToken
					{
						Start = start,
						Length = i - start,
						RawContent = source.Substring(start + 1, i - start - 2),
						IsQuoted = true
					});
					continue;
				}

				if (c == '[')
				{
					int eq = CountEquals(source, i + 1);
					if (i + 1 + eq < source.Length && source[i + 1 + eq] == '[')
					{
						int start = i;
						int contentStart = i + eq + 2;
						int end = FindLongBracketEnd(source, i, eq);

						if (end < 0)
							break;

						int contentEnd = end - eq - 2;
						tokens.Add(new LuaStringToken
						{
							Start = start,
							Length = end - start,
							RawContent = source.Substring(contentStart, contentEnd - contentStart),
							IsQuoted = false
						});

						i = end;
						continue;
					}
				}

				i++;
			}

			return tokens;
		}

		private static int CountEquals(string source, int index)
		{
			int count = 0;
			while (index + count < source.Length && source[index + count] == '=')
				count++;

			return count;
		}

		private static int FindLongBracketEnd(string source, int start, int equals)
		{
			int i = start + equals + 2;
			StringBuilder closing = new StringBuilder("]");
			closing.Append('=', equals);
			closing.Append(']');
			string close = closing.ToString();

			int idx = source.IndexOf(close, i);
			return idx < 0 ? -1 : idx + close.Length;
		}
	}
}
