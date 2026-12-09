using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using IronBrew2.Extensions;

namespace IronBrew2.Obfuscator.Macros
{
	/// <summary>
	/// Builds a per-build string decryptor and the matching encryptor. The
	/// keystream combines two random key tables with a rolling state; XOR itself
	/// is implemented through a nibble lookup table instead of the usual
	/// bit-by-bit loop, so the generated code does not match the classic
	/// IronBrew string decryptor signature.
	/// </summary>
	public class StrEncrypt
	{
		private readonly int[] _key1;
		private readonly int[] _key2;
		private readonly int _seed;
		private readonly int _positionMultiplier;
		private readonly int _positionAddend;
		private readonly bool _xorState;

		public string FunctionName { get; }

		public StrEncrypt(int maxKeyLength)
		{
			FunctionName = NameGenerator.Next("_");

			int len1 = Math.Max(8, Math.Min(maxKeyLength <= 0 ? 32 : maxKeyLength, 64));
			_key1 = Enumerable.Range(0, len1).Select(_ => RandomSource.Next(256)).ToArray();
			_key2 = Enumerable.Range(0, RandomSource.Next(8, 17)).Select(_ => RandomSource.Next(256)).ToArray();
			_seed = RandomSource.Next(256);
			_positionMultiplier = RandomSource.Next(1, 128) * 2 + 1;
			_positionAddend = RandomSource.Next(256);
			_xorState = RandomSource.Next(2) == 0;
		}

		public byte[] Encrypt(byte[] data)
		{
			byte[] result = new byte[data.Length];
			int state = _seed;

			for (int i = 0; i < data.Length; i++)
			{
				state = _xorState
					        ? (state ^ _key1[i % _key1.Length]) & 0xFF
					        : (state + _key1[i % _key1.Length]) & 0xFF;

				int key = state ^ _key2[i % _key2.Length];
				key ^= (i * _positionMultiplier + _positionAddend) & 0xFF;

				result[i] = (byte) (data[i] ^ key);
			}

			return result;
		}

		public string Wrap(byte[] data) =>
			$"({FunctionName}(\"{Escape(Encrypt(data))}\"))";

		public string GetCode()
		{
			StringBuilder xorTable = new StringBuilder(256);
			for (int i = 0; i < 256; i++)
				xorTable.Append(EscapeByte((byte) ((i / 16) ^ (i % 16))));

			return $@"
local function {FunctionName}(b)
	local B, C, T, F = string.byte, string.char, table.concat, math.floor
	local Q = ""{xorTable}""
	local function X(a, b)
		local ah, al, bh, bl = F(a / 16), a % 16, F(b / 16), b % 16
		return B(Q, ah * 16 + bh + 1) * 16 + B(Q, al * 16 + bl + 1)
	end
	local K1, K2 = ""{Escape(_key1)}"", ""{Escape(_key2)}""
	local s, o = {_seed}, {{}}
	for i = 1, #b do
		s = {(_xorState ? "X(s, B(K1, (i - 1) % #K1 + 1))" : "(s + B(K1, (i - 1) % #K1 + 1)) % 256")}
		local k = X(s, B(K2, (i - 1) % #K2 + 1))
		k = X(k, ((i - 1) * {_positionMultiplier} + {_positionAddend}) % 256)
		o[i] = C(X(B(b, i), k))
	end
	return T(o)
end;
";
		}

		private static string Escape(IEnumerable<int> values)
		{
			StringBuilder sb = new StringBuilder();
			foreach (int value in values)
				sb.Append(EscapeByte((byte) value));

			return sb.ToString();
		}

		private static string Escape(byte[] values) =>
			Escape(values.Select(v => (int) v));

		private static string EscapeByte(byte value) =>
			"\\" + value.ToString("D3");
	}
}
