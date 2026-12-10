using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace IronBrew2.Obfuscator.Encryption
{
	/// <summary>
	/// Anti-tamper checks over the embedded bytecode. The checksum is computed
	/// with the same integer-only recurrence in C# and in Lua, so it is stable
	/// across platforms and Lua 5.1's doubles.
	/// </summary>
	public static class VMIntegrityCheck
	{
		private const long Modulus = 2147483648L; // 2^31, exact in doubles

		public static long ComputeChecksum(byte[] data)
		{
			return ComputeChecksum(data, 1, data.Length, 131, 1);
		}

		/// <summary>
		/// Checksum of a 1-based, inclusive slice using a per-checkpoint
		/// multiplier and addend.
		/// </summary>
		public static long ComputeChecksum(byte[] data, int start, int end, int multiplier, int addend)
		{
			long sum = 0;
			int from = Math.Max(0, start - 1);
			int to = Math.Min(data.Length, end);

			for (int i = from; i < to; i++)
				sum = (sum * multiplier + data[i] + (i + 1) * addend) % Modulus;

			return sum;
		}

		public static string GetChecksumCheck(string byteStringName, string crashName, long expected,
		                                      int start, int end, int multiplier, int addend)
		{
			return $@"
do
	local a = 0;
	for c = {start}, {end} do
		a = (a * {multiplier} + Byte({byteStringName}, c) + c * {addend}) % 2147483648;
	end;
	if a ~= {expected} then {crashName}(); end;
end;
";
		}

		/// <summary>
		/// Generates a periodic in-loop check that samples a few fixed bytes of
		/// the embedded bytecode. Cheap enough to run every N VM instructions.
		/// </summary>
		public static string GetLoopCheck(string byteStringName, string crashName, string counterName,
		                                  List<Tuple<int, int>> samples, int interval)
		{
			if (samples == null || samples.Count == 0)
				return "";

			string conditions = string.Join(" or ",
				samples.Select(s => $"Byte({byteStringName}, {s.Item1}) ~= {s.Item2}"));

			return $"{counterName}={counterName}+1; if {counterName} % {interval} == 0 then if {conditions} then {crashName}(); end; end;";
		}
	}
}
