using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using IronBrew2.Bytecode_Library.Bytecode;
using IronBrew2.Bytecode_Library.IR;
using IronBrew2.Extensions;
using IronBrew2.Luau;
using IronBrew2.Obfuscator;
using IronBrew2.Obfuscator.Control_Flow;
using IronBrew2.Obfuscator.Encryption;
using IronBrew2.Obfuscator.VM_Generation;

namespace IronBrew2
{
	public static class IB2
	{
		public const string Version = "3.4.0";

		private static Encoding _fuckingLua = Encoding.Latin1;
		private static string _extractedLuaDirectory;
		private static string _extractedLuauCompiler;

		private static string GetApplicationDirectory()
		{
			string entryAssemblyPath = Assembly.GetEntryAssembly()?.Location;
			if (!string.IsNullOrEmpty(entryAssemblyPath))
			{
				string assemblyDirectory = Path.GetDirectoryName(entryAssemblyPath);
				if (!string.IsNullOrEmpty(assemblyDirectory))
					return assemblyDirectory;
			}

			using (Process process = Process.GetCurrentProcess())
			{
				string processPath = process.MainModule?.FileName;
				if (!string.IsNullOrEmpty(processPath))
				{
					string processDirectory = Path.GetDirectoryName(processPath);
					if (!string.IsNullOrEmpty(processDirectory))
						return processDirectory;
				}
			}

			return AppContext.BaseDirectory;
		}

		/// <summary>
		/// Returns a directory that contains the Lua helper scripts. In a normal
		/// build they sit next to the executable; in a single-file build they are
		/// embedded in the assembly and extracted to a temp folder once.
		/// </summary>
		private static string GetLuaDirectory(string applicationDirectory)
		{
			string local = Path.Combine(applicationDirectory, "Lua", "Minifier", "luasrcdiet.lua");
			if (File.Exists(local))
				return applicationDirectory;

			if (!string.IsNullOrEmpty(_extractedLuaDirectory) &&
			    File.Exists(Path.Combine(_extractedLuaDirectory, "Lua", "Minifier", "luasrcdiet.lua")))
				return _extractedLuaDirectory;

			Assembly assembly = Assembly.GetEntryAssembly() ?? typeof(IB2).Assembly;
			string version = assembly.GetName().Version?.ToString() ?? "0";
			string directory = Path.Combine(Path.GetTempPath(), "IronBrew3-lua-" + version);

			foreach (string resource in assembly.GetManifestResourceNames())
			{
				if (!resource.StartsWith("Lua/", StringComparison.Ordinal))
					continue;

				string relative = resource.Substring("Lua/".Length).Replace('\\', '/');
				string destination = Path.Combine(directory, "Lua", relative);
				string parent = Path.GetDirectoryName(destination);

				if (!string.IsNullOrEmpty(parent))
					Directory.CreateDirectory(parent);

				using Stream stream = assembly.GetManifestResourceStream(resource);
				if (stream == null)
					continue;

				string temporary = destination + ".tmp-" + Environment.ProcessId;
				using (FileStream output = File.Create(temporary))
					stream.CopyTo(output);

				File.Move(temporary, destination, true);
			}

			if (!File.Exists(Path.Combine(directory, "Lua", "Minifier", "luasrcdiet.lua")))
				throw new FileNotFoundException("Embedded Lua helper scripts are missing.");

			_extractedLuaDirectory = directory;
			return directory;
		}

		private static string FindLuaExecutable(string applicationDirectory, params string[] names)
		{
			string extension = Environment.OSVersion.Platform == PlatformID.Win32NT ? ".exe" : "";
			string[] directories = (Environment.GetEnvironmentVariable("PATH") ?? "")
				.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

			foreach (string name in names)
			{
				string executable = Path.HasExtension(name) ? name : name + extension;
				string localPath = Path.Combine(applicationDirectory, executable);
				if (File.Exists(localPath))
					return localPath;

				foreach (string directory in directories)
				{
					string path = Path.Combine(directory, executable);
					if (File.Exists(path))
						return path;
				}
			}

			throw new FileNotFoundException("Required Lua executable not found: " + string.Join(" or ", names));
		}

		private static string ReadProcessOutput(Process process)
		{
			Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
			Task<string> standardError = process.StandardError.ReadToEndAsync();
			process.WaitForExit();
			Task.WaitAll(standardOutput, standardError);

			return standardOutput.Result + standardError.Result;
		}

		private static string CompileLuau(string path, string source, string compiler, int optimizationLevel)
		{
			string sourcePath = Path.Combine(path, "input.luau");
			string bytecodePath = Path.Combine(path, "input.luau.bc");

			File.WriteAllText(sourcePath, source, _fuckingLua);

			Process process = new Process
			{
				StartInfo =
				{
					FileName = compiler,
					Arguments = "--binary -O" + optimizationLevel + " -g0 \"" + sourcePath + "\"",
					UseShellExecute = false,
					RedirectStandardOutput = true,
					RedirectStandardError = true
				}
			};

			process.Start();
			Task<string> errorTask = process.StandardError.ReadToEndAsync();

			using (FileStream output = File.Create(bytecodePath))
				process.StandardOutput.BaseStream.CopyTo(output);

			process.WaitForExit();
			string error = errorTask.Result;

			if (process.ExitCode != 0 || !File.Exists(bytecodePath))
				throw new Exception("Luau compiler failed: " + error);

			return bytecodePath;
		}

		/// <summary>
		/// Resolves the Luau compiler: explicit path, then a compiler embedded in
		/// the executable for the current architecture, then PATH.
		/// </summary>
		private static string GetLuauCompiler(string applicationDirectory, ObfuscationSettings settings)
		{
			if (!string.IsNullOrEmpty(settings.LuauCompilerPath))
				return FindLuaExecutable(applicationDirectory, settings.LuauCompilerPath);

			string embedded = ExtractEmbeddedLuauCompiler();
			if (embedded != null)
				return embedded;

			return FindLuaExecutable(applicationDirectory, "luau-compile");
		}

		private static string ExtractEmbeddedLuauCompiler()
		{
			if (!string.IsNullOrEmpty(_extractedLuauCompiler) && File.Exists(_extractedLuauCompiler))
				return _extractedLuauCompiler;

			if (!OperatingSystem.IsLinux())
				return null;

			string rid;
			switch (RuntimeInformation.ProcessArchitecture)
			{
				case Architecture.X64:
					rid = "linux-x64";
					break;
				case Architecture.Arm64:
					rid = "linux-arm64";
					break;
				case Architecture.Arm:
					rid = "linux-arm";
					break;
				default:
					return null;
			}

			Assembly assembly = Assembly.GetEntryAssembly() ?? typeof(IB2).Assembly;
			using Stream stream = assembly.GetManifestResourceStream("LuauCompile/" + rid);
			if (stream == null)
				return null;

			string version = assembly.GetName().Version?.ToString() ?? "0";
			string directory = Path.Combine(Path.GetTempPath(), "IronBrew3-luau-" + version);
			Directory.CreateDirectory(directory);

			string path = Path.Combine(directory, "luau-compile");
			string temporary = path + ".tmp-" + Environment.ProcessId;

			using (FileStream output = File.Create(temporary))
				stream.CopyTo(output);

			File.Move(temporary, path, true);
			File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

			_extractedLuauCompiler = path;
			return path;
		}

		private static string CompressedOutputBootstrap(string code)
		{
			List<int> compressed = Generator.Compress(_fuckingLua.GetBytes(code));

			int max = compressed.Count == 0 ? 0 : compressed.Max();
			int width = 1;
			long limit = 36;
			while (limit <= max)
			{
				width++;
				limit *= 36;
			}

			StringBuilder data = new StringBuilder(compressed.Count * width);
			foreach (int value in compressed)
			{
				string digits = Generator.ToBase36((ulong) value);
				data.Append('0', width - digits.Length);
				data.Append(digits);
			}

			return "local b='" + data + "';local w=" + width + ";" +
			       "local function d(b)local c,d,e=\"\",\"\",{}local f=256;local g={}for h=0,f-1 do g[h]=string.char(h)end;" +
			       "local i=1;local function k()local m=tonumber(string.sub(b,i,i+w-1),36)i=i+w;return m end;" +
			       "c=string.char(k())e[1]=c;" +
			       "while i<=#b do local n=k()if g[n]then d=g[n]else d=c..string.sub(c,1,1)end;" +
			       "g[f]=c..string.sub(d,1,1)e[#e+1],c,f=d,d,f+1 end;return table.concat(e)end;" +
			       "return (loadstring or load)(d(b))();";
		}

		public static bool Obfuscate(string path, string input, ObfuscationSettings settings, out string error)
		{
			ObfuscationSettings effective = settings;

			if (settings.VmLayers > 2 && (settings.EncryptStrings || settings.EncryptImportantStrings))
			{
				effective = settings.Clone();
				effective.EncryptStrings = false;
				effective.EncryptImportantStrings = false;

				Console.Error.WriteLine(
					"WARNING: string encryption is disabled for 3+ VM layers (bytecode keystream protection still applies).");
			}

			return ObfuscateLayered(path, input, effective, Math.Max(1, settings.VmLayers), out error);
		}

		private static bool ObfuscateLayered(string path, string input, ObfuscationSettings settings, int layers, out string error)
		{
			try
			{
				error = "";
				Directory.CreateDirectory(path);

				string applicationDirectory = GetApplicationDirectory();
				string luaDirectory = GetLuaDirectory(applicationDirectory);
				string minifier = Path.Combine(luaDirectory, "Lua", "Minifier", "luasrcdiet.lua");

				if (!File.Exists(minifier))
					throw new FileNotFoundException("Lua minifier script not found.", minifier);

				if (!File.Exists(input))
					throw new Exception("Invalid input file.");

				bool isLuau = layers == settings.VmLayers &&
				              (settings.UseLuau ||
				               string.Equals(Path.GetExtension(input), ".luau", StringComparison.OrdinalIgnoreCase));

				Chunk lChunk;

				if (isLuau)
				{
					Console.WriteLine("Compiling Luau...");

					string source = new ConstantEncryption(settings, File.ReadAllText(input, _fuckingLua)).EncryptStrings();

					string luauCompiler;
					try
					{
						luauCompiler = GetLuauCompiler(applicationDirectory, settings);
					}
					catch (FileNotFoundException)
					{
						throw new FileNotFoundException(
							"luau-compile was not found. This build has no embedded compiler for your platform; " +
							"install the Luau tools, put luau-compile on PATH, or pass --luau-compile <path>.");
					}

					string luauBytecode = CompileLuau(path, source, luauCompiler, settings.LuauOptimizationLevel);

					LuauBytecodeFile luauFile = LuauDeserializer.Deserialize(File.ReadAllBytes(luauBytecode));
					lChunk = new LuauTranslator(luauFile, settings).Translate();
				}
				else
				{
					string luac = FindLuaExecutable(applicationDirectory, "luac", "luac5.1");
					string luajit = FindLuaExecutable(applicationDirectory, "luajit");

					string l = Path.Combine(path, "luac.out");

					Console.WriteLine("Checking file...");
					if (File.Exists(l))
						File.Delete(l);

					Process proc = new Process
					       {
						       StartInfo =
						       {
							       FileName  = luac,
							       Arguments = "-o \"" + l + "\" \"" + input + "\"",
							       UseShellExecute = false,
							       RedirectStandardError = true,
							       RedirectStandardOutput = true
						       }
					       };

					string err = "";

					proc.Start();
					err = ReadProcessOutput(proc);

					if (proc.ExitCode != 0 || !File.Exists(l))
					{
						error = (string.IsNullOrWhiteSpace(err) ? "Lua compiler exited with code " + proc.ExitCode + "." : err) +
					        "\nHint: if this is Luau code, pass --luau (requires luau-compile on PATH or --luau-compile <path>).";
						return false;
					}

					File.Delete(l);
					string t0 = Path.Combine(path, "t0.lua");

					Console.WriteLine("Stripping comments...");
					if (File.Exists(t0))
						File.Delete(t0);
					err = "";

					proc = new Process
					       {
						       StartInfo =
						       {
							       FileName = luajit,
							       Arguments =
								       "\"" + minifier + "\" --noopt-whitespace --noopt-emptylines --noopt-numbers --noopt-locals --noopt-strings --opt-comments \"" +
								       input                                                       +
								       "\" -o \""                                                  + t0 + "\"",
							       UseShellExecute        = false,
							       RedirectStandardError  = true,
							       RedirectStandardOutput = true
						       }
					       };

					proc.Start();
					err = ReadProcessOutput(proc);

					if (proc.ExitCode != 0 || !File.Exists(t0))
					{
						error = string.IsNullOrWhiteSpace(err) ? "Lua minifier exited with code " + proc.ExitCode + "." : err;
						return false;
					}

					string t1 = Path.Combine(path, "t1.lua");

					Console.WriteLine("Compiling...");

					File.WriteAllText(t1, new ConstantEncryption(settings, File.ReadAllText(t0, _fuckingLua)).EncryptStrings());
					if (File.Exists(l))
						File.Delete(l);
					err = "";
					proc = new Process
					       {
						       StartInfo =
						       {
							       FileName  = luac,
							       Arguments = "-o \"" + l + "\" \"" + t1 + "\"",
							       UseShellExecute = false,
							       RedirectStandardError = true,
							       RedirectStandardOutput = true
						       }
					       };

					proc.Start();
					err = ReadProcessOutput(proc);

					if (proc.ExitCode != 0 || !File.Exists(l))
					{
						error = (string.IsNullOrWhiteSpace(err) ? "Lua compiler exited with code " + proc.ExitCode + "." : err) +
					        "\nHint: if this is Luau code, pass --luau (requires luau-compile on PATH or --luau-compile <path>).";
						return false;
					}

					Console.WriteLine("Obfuscating...");

					Deserializer des = new Deserializer(File.ReadAllBytes(l));
					lChunk = des.DecodeFile();
				}

				if (settings.ControlFlow)
				{
					CFContext cf = new CFContext(lChunk, settings);
					cf.DoChunks();
				}

				if (!string.IsNullOrEmpty(settings.WatermarkId))
				{
					lChunk.Constants.Add(new Constant
					{
						Type = ConstantType.String,
						Data = settings.WatermarkId
					});
					lChunk.UpdateMappings();
				}

				string licenseCode = "";
				if (!string.IsNullOrEmpty(settings.LicenseCheckStub))
				{
					if (!File.Exists(settings.LicenseCheckStub))
						throw new FileNotFoundException("License check stub not found.", settings.LicenseCheckStub);

					licenseCode = File.ReadAllText(settings.LicenseCheckStub, _fuckingLua);
				}

				Console.WriteLine("Serializing...");
				
				//shuffle stuff
				//lChunk.Constants.Shuffle();
				//lChunk.Functions.Shuffle();

				ObfuscationContext context = new ObfuscationContext(lChunk);

				string t2 = Path.Combine(path, "t2.lua");
				string c = new Generator(context).GenerateVM(settings, licenseCode);

				//string byteLocal = c.Substring(null, "\n");
				//string rest = c.Substring("\n");

				File.WriteAllText(t2, c, _fuckingLua);

				string t3 = Path.Combine(path, "t3.lua");
				
				Console.WriteLine("Minifying...");
				if (File.Exists(t3))
					File.Delete(t3);
				
				Process minifyProc = new Process
				       {
					       StartInfo =
					       {
						       FileName = FindLuaExecutable(applicationDirectory, "luajit"),
						       Arguments =
							       "\"" + minifier + "\" --maximum --opt-entropy --opt-emptylines --opt-eols --opt-numbers --opt-whitespace --opt-locals --noopt-strings \"" +
							       t2                                                                                                                                                +
							       "\" -o \"" + 
							        t3 + 
							       "\""
								,
						       UseShellExecute        = false,
						       RedirectStandardError  = true,
						       RedirectStandardOutput = true
					       }
				       };

				minifyProc.Start();
				string minifierError = ReadProcessOutput(minifyProc);

				if (minifyProc.ExitCode != 0 || !File.Exists(t3))
				{
					error = "Lua minifier exited with code " + minifyProc.ExitCode + ": " + minifierError;
					return false;
				}
				
				string finalCode = File.ReadAllText(t3, _fuckingLua).Replace("\n", " ");
				if (settings.CompressOutput)
					finalCode = CompressedOutputBootstrap(finalCode);

				Console.WriteLine("Watermark...");
				
				File.WriteAllText(Path.Combine(path, "out.lua"), @"--[[
IronBrew3:tm: obfuscation; Version " + IB2.Version + @"

........................................................................................................................................................................................................
........................................................................................................................................................................................................
.....,,...,.............................................................................................................................................................................................
.... MMMMM,.............................................................................................................................................................................................
....MMMMMMM,............................................................................................................................................................................................
....MMMMMMM,............................................................................................................................................................................................
....,MMMMMO.............................................................................................................................................................................................
......,.................................................................................................................................................................................................
..................................................,,,,,,............................................Z$$.................................................................................................
...................................................:::::............................................MMMO................................................................................................
.....:???? ,.......:????....,.8MMMMM,.......,,,MMMMI???INMMM.,................,.?ZMMMMDI:,,.........MMM$................................................................................................
.....MMMMM?,.......MMMMM,,.OMMMMMMMM......, 7MM+?+++++++++?+DM$ .............MMMMMMMMMMMMMM ,,......MMM$................................................................................................
.....MMMMM?,.......MMMMM..NMMMMMMMMM.,...,$M7++++++++++++++++++M$ .........MMMMMMMMMMMMMMMMMN .,....MMM$................................................................................................
.....MMMMM?,.......MMMMMMMMMMM8..,,,.,..,MM?++++++++++++++++++++MM,,......MMMMMMMM~,.+MMMMMMMM......MMM$................................................................................................
.....MMMMM?,.......MMMMMMMMZ ,,.......MMMMMMMMMMMMMDZZZZMMMMMMMMMMMMM ...MMMMMM,,,....., MMMMMM.....MMM$................................,.,,............................................................
.....MMMMM?,.......MMMMMMM:............MMMMMMMMMMMMMMMMMMMMMMMMMMMMM....MMMMMD,...........MMMMMM.,..MMM$...:MMMMMMMM:,........8MMM:.,DMMMMM,......?MMMMMMMMI.........MMMM......... MMM,.........MMMI....
.....MMMMM?,.......MMMMMM+............,M?+MMMMMMMMMM++?DMMMMMMMMM?+M,...MMMMM,.............MMMMM,,..MMM$,NMMMMMMMMMMMM8,.,....MMMM,NMMMMMMM,..,,MMMMMMMMMMMMMM.,.....MMMM.........7MMM7.........MMM$....
.....MMMMM?,.......MMMMMM,............,M?++MMMMMMMM7++++MMMMMMMM$??MM,,+MMMMM,.............MMMMM=...MMM$,MMMZ...,?MMMMMM,.....MMMMMMMMM,......DMMMMM:,....MMMMMN,....MMMM.........7MMM7.........MMM$....
.....MMMMM?,.......MMMMMM.............MM+??+MMMMMMM?++++MMMMMMMD??+$M,.MMMMM?.............,MMMMM?...MMM$,M,.,...,,,,MMMMM,....MMMMMM,,,,....,MMMMM,..,....,.MDNN$....MMMM.........7MMM7.........MMM$....
.....MMMMM?,.......MMMMM?,............MM??++???????++++++?????+++++7M..$MMMM,.............,?MMMM.,..MMM$.............OMMMM....MMMMM.........$MMMM,....... MMMMMM.,...MMMM.........7MMM7.........MMM$....
.....MMMMM?,.......MMMMM=,............NM?+++++++++++++++++++++++++?$M..MMMMM+,............,+MMMM+,..NMN$..............MMMM+,..MMMMM.........MMMM......,?MMMMM?.,.....MMMM.........7MMM7.........MMM$....
.....MMMMM?,.......MMMMM,,............,M+?+++++++?++++++++?+?++++++M7,,DMMMM:...............MMMM:,..MMMN.,............$MMM7...MMMM=.........MMMM....,DMMMMM..........MMMM.........7MMM7.........MMM$....
.....MMMMM?,.......MMMMM,,............:M$?++++?MM+++++++++DM?+++++?M,,,DMMMM+,..............MMMM+,..MMMM.,............?NMM?,..ZMMM,,........MMMM.,.MMMMMM,,..........MMMM,........7MMM7.........MMM$....
.....MMMMM?,.......MMMMM,,.............,M=++++++DMD++?++DMM+++++++M:...$MMMM.,..............MMMM ,..MMMM..............OMMM,,..OMMM,,........MMMM.,MMMM?,,......MNZ,,,MMMM.........IMMM?,........MMM?....
.....MMMMM?,.......MMMMM,,...............M+?+++++?+ZMMMN+++?+++++M7,...$MMMM................MMMM.,..=MMMN,..........,,MNMM.,..OMMM,.........?MMMI.,M..........,MMM,.,NMMM,........IMMMI.........MMM?....
.....MMMMM?,.......MMMMM,,................M7+?+++++++++++++++++IM,,....$MMMM,...............MMMM,....MMMMN.,......,,.MMMM,....OMMM,,........,MMMMN..........,+MMM,...,MMMN,.....,,MMMMM,,,.....MMMM.....
.....MMMMM?,.......MMMMM,,................,MM++++?++++++++????MM.......$MMMM,...............MMMM,.....MNMMM$,......MMMMM .....OMMM,,..........MMMMM~......,,MMMM ,....MMMMM,,,..~MMMMMMM~,,,.,MMMMM.....
.....MMMMM?,.......MMMMM,,.................,,MMD+++++++++++$MM,.,......$MMMM,...............MMMM,.....,+NMMMMMMMMMMMMMM..,....OMMM,,.......... +NMMMMMMMMMMMMMM,.......MMMMMMMMMMMMN,NMMMMMMMMMMMN,.....
.....MMMMM?........MMMMM,,.....................::MMMMMMMMM$.,.........,ZMMMM,,..............MMMM,,......, MMMMMMMMMM:.,,......+MMM................MMMMMMMMMM7,,,......,.,MMMMMMMMN.:...MMMMMMMMM,,......
..........,.......,,.....,.........................,,,,.,...................................................,.,,.,,,...........,,,..................,,..,,,,..............,,..,,,.......,,.,,,,.........
........................................................................................................................................................................................................
]]

" + finalCode, _fuckingLua);

				if (layers > 1)
				{
					string nextInput = Path.Combine(path, "layer" + layers + ".lua");
					File.Copy(Path.Combine(path, "out.lua"), nextInput, true);

					RandomSource.Reseed(unchecked(RandomSource.CurrentSeed * 1664525 + layers * 1013904223));

					Console.WriteLine("Applying VM layer " + (settings.VmLayers - layers + 2) + "/" + settings.VmLayers + "...");
					return ObfuscateLayered(path, nextInput, settings, layers - 1, out error);
				}

				return true;
			}
			catch (Exception e)
			{
				Console.WriteLine("ERROR");
				Console.WriteLine(e);

				error = e.ToString();
				return false;
			}
		}
	}
}