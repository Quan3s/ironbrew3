using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using IronBrew2.Obfuscator.Macros;

namespace IronBrew2.Obfuscator.Encryption
{
	public class ConstantEncryption
	{
		private string _src;
		private ObfuscationSettings _settings;

		public static byte[] UnescapeLuaString(string str)
		{
			List<byte> bytes = new List<byte>();
			
			int i = 0;
			while (i < str.Length)
			{
				char cur = str[i++];
				if (cur == '\\')
				{
					char next = str[i++];

					switch (next)
					{
						case 'a':
							bytes.Add((byte) '\a');
							break;

						case 'b':
							bytes.Add((byte) '\b');
							break;

						case 'f':
							bytes.Add((byte) '\f');
							break;

						case 'n':
							bytes.Add((byte) '\n');
							break;

						case 'r':
							bytes.Add((byte) '\r');
							break;

						case 't':
							bytes.Add((byte) '\t');
							break;

						case 'v':
							bytes.Add((byte) '\v');
							break;

						default:
						{
							if (!char.IsDigit(next))
								bytes.Add((byte) next);
							else // \001, \55h, etc
							{
								string s = next.ToString(); 
								for (int j = 0; j < 2; j++, i++)
								{
									if (i == str.Length)
										break;

									char n = str[i];
									if (char.IsDigit(n))
										s = s + n;
									else
										break;
								}

								bytes.Add((byte) int.Parse(s));
							}

							break;
						}
					}
				}
				else
					bytes.Add((byte) cur);
			}

			return bytes.ToArray();
		}

		private static bool IsImportant(string content)
		{
			string lower = content.ToLowerInvariant();
			return new[] {"http", "function", "metatable", "local"}.Any(lower.Contains);
		}

		public string EncryptStrings()
		{
			List<LuaStringToken> tokens = LuaSourceScanner.FindStrings(_src);
			if (tokens.Count == 0)
				return _src;

			StrEncrypt encryptor = new StrEncrypt(_settings.DecryptTableLen);
			bool[] encrypt = new bool[tokens.Count];
			byte[][] payloads = new byte[tokens.Count][];
			bool any = false;

			for (int i = 0; i < tokens.Count; i++)
			{
				LuaStringToken token = tokens[i];

				byte[] raw = token.IsQuoted
					             ? UnescapeLuaString(token.RawContent)
					             : Encoding.Latin1.GetBytes(token.RawContent);

				string content = Encoding.Latin1.GetString(raw);
				bool marked = content.StartsWith("[STR_ENCRYPT]");

				if (marked)
					content = content.Substring(13);

				bool important = _settings.EncryptImportantStrings && IsImportant(content);
				if (marked || _settings.EncryptStrings || important)
				{
					encrypt[i] = true;
					payloads[i] = Encoding.Latin1.GetBytes(content);
					any = true;
				}
			}

			if (!any)
				return _src;

			StringBuilder body = new StringBuilder(_src.Length + 1024);
			int last = 0;

			for (int i = 0; i < tokens.Count; i++)
			{
				LuaStringToken token = tokens[i];

				body.Append(_src, last, token.Start - last);

				if (encrypt[i])
					body.Append(encryptor.Wrap(payloads[i]));
				else
					body.Append(_src, token.Start, token.Length);

				last = token.Start + token.Length;
			}

			body.Append(_src, last, _src.Length - last);

			string decryptor = encryptor.GetCode();

			if (_src.StartsWith("#"))
			{
				int newline = _src.IndexOf('\n');
				if (newline >= 0)
				{
					int shebangLength = newline + 1;
					return _src.Substring(0, shebangLength) + decryptor +
					       body.ToString(shebangLength, body.Length - shebangLength);
				}
			}

			return decryptor + body;
		}

		public ConstantEncryption(ObfuscationSettings settings, string source)
		{
			_settings = settings;
			_src = source;
		}
	}
}
