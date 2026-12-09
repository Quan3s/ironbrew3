namespace IronBrew2.Obfuscator
{
	public class ObfuscationSettings
	{
		public bool EncryptStrings;
		public bool EncryptImportantStrings;
		public bool ControlFlow;
		public bool BytecodeCompress;
		public int DecryptTableLen;
		public bool PreserveLineInfo;
		public bool Mutate;
		public bool SuperOperators;
		public int MaxMiniSuperOperators;
		public int MaxMegaSuperOperators;
		public int MaxMutations;

		/// <summary>Verify the embedded bytecode checksum and opcode ranges at runtime.</summary>
		public bool IntegrityCheck;

		/// <summary>Detect environment replacement through setfenv.</summary>
		public bool AntiSetfenv;

		/// <summary>
		/// Enables aggressive comparison rewriting (TestPreserve). This pass is
		/// still experimental because it can interact badly with complex
		/// control flow, so it is off by default.
		/// </summary>
		public bool ExperimentalControlFlow;

		/// <summary>Treat the input as Luau source (compiled with luau-compile).</summary>
		public bool UseLuau;

		/// <summary>Optional path to luau-compile; PATH is used when null.</summary>
		public string LuauCompilerPath;

		/// <summary>Luau compiler optimization level (0..2).</summary>
		public int LuauOptimizationLevel;

		public ObfuscationSettings()
		{
			EncryptStrings = true;
			EncryptImportantStrings = true;
			ControlFlow = true;
			BytecodeCompress = true;
			DecryptTableLen = 500;
			PreserveLineInfo = false;
			Mutate = true;
			SuperOperators = true;
			MaxMegaSuperOperators = 120;
			MaxMiniSuperOperators = 120;
			MaxMutations = 200;
			IntegrityCheck = true;
			AntiSetfenv = true;
			ExperimentalControlFlow = false;
			UseLuau = false;
			LuauCompilerPath = null;
			LuauOptimizationLevel = 0;
		}
	}
}
