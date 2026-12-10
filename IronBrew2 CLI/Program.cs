using System;
using System.IO;
using IronBrew2;
using IronBrew2.Extensions;
using IronBrew2.Obfuscator;

namespace IronBrew3_CLI
{
	class Program
	{
		private const string Version = IB2.Version;

		private static void PrintUsage()
		{
			Console.WriteLine(@"IronBrew3 " + Version + @" - VM-based Lua 5.1 obfuscator

Usage:
  IronBrew3 <input.lua> [options]

Options:
  -o, --output <file>              Output file (default: out.lua)
  --seed <value>                  Deterministic build seed (any string, 64-bit)
  --quiet                         Suppress obfuscation progress output

  --[no-]control-flow             Enable/disable control-flow transforms
  --experimental-cf               Enable experimental comparison rewriting
  --[no-]mutate                   Enable/disable opcode mutations
  --[no-]super-operators          Enable/disable super operators
  --max-mutations <n>             Maximum opcode mutations
  --max-mega-super <n>            Maximum mega super operators
  --max-mini-super <n>            Maximum mini super operators
  --[no-]compress                Enable/disable bytecode compression
  --[no-]compress-output         Compress the generated VM source (smaller file)
  --[no-]encrypt-strings         Encrypt every string literal
  --[no-]encrypt-important       Encrypt security-relevant string literals
  --decrypt-table-len <n>         String decryptor key length cap
  --[no-]integrity               Runtime bytecode integrity checks
  --[no-]anti-setfenv            Detect environment replacement
  --[no-]line-info               Preserve line information
  --luau                         Treat input as Luau source
  --luau-compile <path>          Path to luau-compile (implies --luau)
  --luau-opt <0|1|2>             Luau compiler optimization level
  --watermark <id>               Hidden build identifier (auto-generated if omitted)
  --[no-]anti-hook               Detect hooked/replaced globals
  --integrity-checkpoints <n>    Independent integrity checkpoints (1..8)
  --vm-layers <n>                Nested VM layers (1..3; default 1)
  --license-check-stub <file>    Lua snippet injected before the VM entrypoint
  --keep-temp                    Keep the temporary work directory
  -h, --help                     Show this help
  --version                       Show version

Examples:
  IronBrew3 script.lua -o protected.lua
  IronBrew3 script.lua --no-control-flow --seed 1234
");
		}

		private static string Require(string[] args, ref int index)
		{
			if (index + 1 >= args.Length)
				throw new ArgumentException("Missing value for option " + args[index]);

			return args[++index];
		}

		private static int ParseInt(string[] args, ref int index)
		{
			string value = Require(args, ref index);
			if (!int.TryParse(value, out int result))
				throw new ArgumentException("Invalid number: " + value);

			return result;
		}

		static int Main(string[] args)
		{
			bool help = Array.Exists(args, a => a == "-h" || a == "--help");
			bool version = Array.Exists(args, a => a == "--version");

			if (version)
			{
				Console.WriteLine("IronBrew3 " + Version);
				return 0;
			}

			if (help || args.Length == 0)
			{
				PrintUsage();
				return args.Length == 0 ? 2 : 0;
			}

			string input = null;
			string output = "out.lua";
			bool quiet = false;
			bool keepTemp = false;
			string seed = null;
			ObfuscationSettings settings = new ObfuscationSettings();

			try
			{
				for (int i = 0; i < args.Length; i++)
				{
					switch (args[i])
					{
						case "-o":
						case "--output":
							output = Require(args, ref i);
							break;
						case "--seed":
							seed = Require(args, ref i);
							break;
						case "--quiet":
							quiet = true;
							break;
						case "--keep-temp":
							keepTemp = true;
							break;
						case "--control-flow":
							settings.ControlFlow = true;
							break;
						case "--no-control-flow":
							settings.ControlFlow = false;
							break;
						case "--experimental-cf":
							settings.ExperimentalControlFlow = true;
							settings.ControlFlow = true;
							break;
						case "--luau":
							settings.UseLuau = true;
							break;
						case "--luau-compile":
							settings.LuauCompilerPath = Require(args, ref i);
							settings.UseLuau = true;
							break;
						case "--luau-opt":
							settings.LuauOptimizationLevel = ParseInt(args, ref i);
							if (settings.LuauOptimizationLevel < 0 || settings.LuauOptimizationLevel > 2)
								throw new ArgumentException("--luau-opt must be 0, 1 or 2.");
							break;
						case "--watermark":
							settings.WatermarkId = Require(args, ref i);
							break;
						case "--anti-hook":
							settings.AntiHook = true;
							break;
						case "--no-anti-hook":
							settings.AntiHook = false;
							break;
						case "--integrity-checkpoints":
							settings.IntegrityCheckpoints = ParseInt(args, ref i);
							if (settings.IntegrityCheckpoints < 1 || settings.IntegrityCheckpoints > 8)
								throw new ArgumentException("--integrity-checkpoints must be between 1 and 8.");
							break;
						case "--vm-layers":
							settings.VmLayers = ParseInt(args, ref i);
							if (settings.VmLayers < 1 || settings.VmLayers > 3)
								throw new ArgumentException("--vm-layers must be between 1 and 3.");
							break;
						case "--license-check-stub":
							settings.LicenseCheckStub = Require(args, ref i);
							break;
						case "--compress-output":
							settings.CompressOutput = true;
							break;
						case "--no-compress-output":
							settings.CompressOutput = false;
							break;
						case "--mutate":
							settings.Mutate = true;
							break;
						case "--no-mutate":
							settings.Mutate = false;
							break;
						case "--super-operators":
							settings.SuperOperators = true;
							break;
						case "--no-super-operators":
							settings.SuperOperators = false;
							break;
						case "--max-mutations":
							settings.MaxMutations = ParseInt(args, ref i);
							break;
						case "--max-mega-super":
							settings.MaxMegaSuperOperators = ParseInt(args, ref i);
							break;
						case "--max-mini-super":
							settings.MaxMiniSuperOperators = ParseInt(args, ref i);
							break;
						case "--compress":
							settings.BytecodeCompress = true;
							break;
						case "--no-compress":
							settings.BytecodeCompress = false;
							break;
						case "--encrypt-strings":
							settings.EncryptStrings = true;
							break;
						case "--no-encrypt-strings":
							settings.EncryptStrings = false;
							break;
						case "--encrypt-important":
							settings.EncryptImportantStrings = true;
							break;
						case "--no-encrypt-important":
							settings.EncryptImportantStrings = false;
							break;
						case "--decrypt-table-len":
							settings.DecryptTableLen = ParseInt(args, ref i);
							break;
						case "--integrity":
							settings.IntegrityCheck = true;
							break;
						case "--no-integrity":
							settings.IntegrityCheck = false;
							break;
						case "--anti-setfenv":
							settings.AntiSetfenv = true;
							break;
						case "--no-anti-setfenv":
							settings.AntiSetfenv = false;
							break;
						case "--line-info":
							settings.PreserveLineInfo = true;
							break;
						case "--no-line-info":
							settings.PreserveLineInfo = false;
							break;
						default:
							if (args[i].StartsWith("-"))
								throw new ArgumentException("Unknown option: " + args[i]);

							if (input != null)
								throw new ArgumentException("Multiple input files specified.");

							input = args[i];
							break;
					}
				}

				if (input == null)
				{
					PrintUsage();
					return 2;
				}

				if (!File.Exists(input))
				{
					Console.Error.WriteLine("ERR: input file not found: " + input);
					return 1;
				}

				if (seed != null)
				{
					RandomSource.Reseed(seed);
				}
				else
				{
					string generated = RandomSource.GenerateSeedString();
					RandomSource.Reseed(generated);
					if (!quiet)
						Console.WriteLine("Seed: " + generated);
				}

				if (string.IsNullOrEmpty(settings.WatermarkId))
				{
					settings.WatermarkId = seed != null
						? "IB3-" + RandomSource.HashSeed(seed).ToString("X16")
						: "IB3-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" +
						  RandomSource.Next(0x100000, 0x1000000).ToString("X6");
				}

				if (!quiet)
				{
					Console.WriteLine("Watermark: " + settings.WatermarkId);
					if (settings.VmLayers > 3)
						Console.Error.WriteLine("WARNING: each VM layer multiplies output size and runtime cost; " +
						                        "more than 3 layers is rarely practical.");
				}

				string tempDirectory = Path.Combine(Path.GetTempPath(), "IronBrew3-" + Guid.NewGuid().ToString("N"));
				Directory.CreateDirectory(tempDirectory);
				if (keepTemp)
					Console.Error.WriteLine("Temp directory: " + tempDirectory);

				TextWriter originalOut = Console.Out;
				try
				{
					if (quiet)
						Console.SetOut(TextWriter.Null);

					if (!IB2.Obfuscate(tempDirectory, Path.GetFullPath(input), settings, out string err))
					{
						Console.SetOut(originalOut);
						Console.Error.WriteLine("ERR: " + err);
						return 1;
					}

					Console.SetOut(originalOut);

					string outputPath = Path.GetFullPath(output);
					string outputDirectory = Path.GetDirectoryName(outputPath);
					if (!string.IsNullOrEmpty(outputDirectory))
						Directory.CreateDirectory(outputDirectory);

					File.Copy(Path.Combine(tempDirectory, "out.lua"), outputPath, true);
					Console.WriteLine("Wrote " + output);

					string logPath = Path.Combine(Directory.GetCurrentDirectory(), "ironbrew-builds.log");
					string seedLabel = (RandomSource.CurrentSeedText ?? "")
					                    .Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
					File.AppendAllText(logPath,
						$"{DateTime.UtcNow:O}\t{settings.WatermarkId}\tseed={seedLabel}\t" +
						$"layers={settings.VmLayers}\tinput={Path.GetFullPath(input)}\n");

					return 0;
				}
				finally
				{
					Console.SetOut(originalOut);
					if (!keepTemp)
						Directory.Delete(tempDirectory, true);
				}
			}
			catch (ArgumentException e)
			{
				Console.Error.WriteLine("ERR: " + e.Message);
				return 2;
			}
		}
	}
}
