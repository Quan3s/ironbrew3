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
			long sum = 0;
			for (int i = 0; i < data.Length; i++)
				sum = (sum * 131 + data[i] + (i + 1)) % Modulus;

			return sum;
		}

		public static string GetChecksumCheck(string byteStringName, string crashName, long expected)
		{
			return $@"
do
	local a, b = 0;
	for c = 1, #{byteStringName} do
		a = (a * 131 + Byte({byteStringName}, c) + c) % 2147483648;
	end;
	if a ~= {expected} then {crashName}(); end;
end;
";
		}
	}
}
