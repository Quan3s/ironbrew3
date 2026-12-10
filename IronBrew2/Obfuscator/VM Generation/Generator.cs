using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using IronBrew2.Bytecode_Library.Bytecode;
using IronBrew2.Bytecode_Library.IR;
using IronBrew2.Extensions;
using IronBrew2.Obfuscator.Opcodes;
using IronBrew2.Obfuscator.Macros;
using IronBrew2.Obfuscator.Encryption;

namespace IronBrew2.Obfuscator.VM_Generation
{
	public class Generator
	{
		private ObfuscationContext _context;
		
		public Generator(ObfuscationContext context) =>
			_context = context;

		public bool IsUsed(Chunk chunk, VOpcode virt)
		{
			bool isUsed = false;
			foreach (Instruction ins in chunk.Instructions)
				if (virt.IsInstruction(ins))
				{
					if (!_context.InstructionMapping.ContainsKey(ins.OpCode))
						_context.InstructionMapping.Add(ins.OpCode, virt);

					ins.CustomData = new CustomInstructionData {Opcode = virt};
					isUsed = true;
				}

			foreach (Chunk sChunk in chunk.Functions)
				isUsed |= IsUsed(sChunk, virt);

			return isUsed;
		}

		public static List<int> Compress(byte[] uncompressed)
		{
			// build the dictionary
			Dictionary<string, int> dictionary = new Dictionary<string, int>();
			for (int i = 0; i < 256; i++)
				dictionary.Add(((char)i).ToString(), i);
 
			string    w          = string.Empty;
			List<int> compressed = new List<int>();
 
			foreach (byte b in uncompressed)
			{
				string wc = w + (char)b;
				if (dictionary.ContainsKey(wc))
					w = wc;
				
				else
				{
					// write w to output
					compressed.Add(dictionary[w]);
					// wc is a new sequence; add it to the dictionary
					dictionary.Add(wc, dictionary.Count);
					w = ((char) b).ToString();
				}
			}
 
			// write remaining output if necessary
			if (!string.IsNullOrEmpty(w))
				compressed.Add(dictionary[w]);
 
			return compressed;
		}

		public static string ToBase36(ulong value)
        {
            const string base36 = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            var sb = new StringBuilder(13);
            do
            {
                sb.Insert(0, base36[(byte)(value % 36)]);
                value /= 36;
            } while (value != 0);
            return sb.ToString();
        }

		public static string CompressedToString(List<int> compressed)
		{
			StringBuilder sb = new StringBuilder();
			foreach (int i in compressed)
			{
				string n = ToBase36((ulong)i);
				
				sb.Append(ToBase36((ulong)n.Length));
				sb.Append(n);
			}

			return sb.ToString();
		}

		public static int Base36Width(List<int> values)
		{
			int max = values.Count == 0 ? 0 : values.Max();
			int width = 1;
			long limit = 36;
			while (limit <= max)
			{
				width++;
				limit *= 36;
			}

			return width;
		}

		public static string FixedBase36(List<int> values, int width)
		{
			StringBuilder sb = new StringBuilder(values.Count * width);
			foreach (int value in values)
			{
				string digits = ToBase36((ulong) value);
				sb.Append('0', width - digits.Length);
				sb.Append(digits);
			}

			return sb.ToString();
		}

		public List<OpMutated> GenerateMutations(List<VOpcode> opcodes)
		{
			List<OpMutated> mutated = new List<OpMutated>();

			foreach (VOpcode opc in opcodes)
			{
				if (opc is OpSuperOperator)
					continue;

				for (int i = 0; i < RandomSource.Next(8, 81); i++)
				{
					int[] rand = {0, 1, 2};
					do
					{
						rand.Shuffle();
					} while (rand[0] == 0 && rand[1] == 1 && rand[2] == 2);

					OpMutated mut = new OpMutated();

					mut.Registers = rand;
					mut.Mutated = opc;
						
					mutated.Add(mut);
				}
			}

			mutated.Shuffle();
			return mutated;
		}

		public void FoldMutations(List<OpMutated> mutations, HashSet<OpMutated> used, Chunk chunk)
		{
			bool[] skip = new bool[chunk.Instructions.Count + 1];
			
			for (int i = 0; i < chunk.Instructions.Count; i++)
			{
				Instruction opc = chunk.Instructions[i];

				switch (opc.OpCode)
				{
					case Opcode.Closure:
						for (int j = 1; j <= ((Chunk) opc.RefOperands[0]).UpvalueCount; j++)
							skip[i + j] = true;

						break;
				}
			}
			
			for (int i = 0; i < chunk.Instructions.Count; i++)
			{
				if (skip[i])
					continue;
				
				Instruction opc = chunk.Instructions[i];
				CustomInstructionData data = opc.CustomData;

				if (data == null || opc.InstructionType != InstructionType.ABC)
					continue;

				// These opcodes rewrite their instruction type or jump payload
				// when mutated, so permuting A/B/C would desynchronize the
				// handler from the serializer.
				switch (opc.OpCode)
				{
					case Opcode.LoadConst:
					case Opcode.Move:
					case Opcode.LoadBool:
					case Opcode.LoadNil:
					case Opcode.Add:
					case Opcode.Sub:
					case Opcode.Mul:
					case Opcode.Div:
					case Opcode.Mod:
					case Opcode.Pow:
					case Opcode.GetTable:
					case Opcode.SetTable:
					case Opcode.Unm:
					case Opcode.Not:
					case Opcode.Len:
					case Opcode.Concat:
						break;
					default:
						continue;
				}
				
				foreach (OpMutated mut in mutations)
					if (data.Opcode == mut.Mutated && data.WrittenOpcode == null)
					{
						if (!used.Contains(mut))
							used.Add(mut);

						data.Opcode = mut;
						break;
					}
			}
			
			foreach (Chunk _c in chunk.Functions)
				FoldMutations(mutations, used, _c);
		}

		public List<OpSuperOperator> GenerateSuperOperators(Chunk chunk, int maxSize, int minSize = 5)
		{
			List<OpSuperOperator> results = new List<OpSuperOperator>();

			bool[] skip = new bool[chunk.Instructions.Count + 1];

			for (int i = 0; i < chunk.Instructions.Count - 1; i++)
			{
				switch (chunk.Instructions[i].OpCode)
				{
					case Opcode.Closure:
					{
						skip[i] = true;
						for (int j = 0; j < ((Chunk) chunk.Instructions[i].RefOperands[0]).UpvalueCount; j++)
							skip[i + j + 1] = true;
							
						break;
					}

					case Opcode.Eq:
					case Opcode.Lt:
					case Opcode.Le:
					case Opcode.Test:
					case Opcode.TestSet:
					case Opcode.TForLoop:
					case Opcode.SetList:
					case Opcode.LoadBool when chunk.Instructions[i].C != 0:
						skip[i + 1] = true;
						break;

					case Opcode.ForLoop:
					case Opcode.ForPrep:
					case Opcode.Jmp:
						chunk.Instructions[i].UpdateRegisters();
						
						skip[i + 1] = true;
						skip[i + chunk.Instructions[i].B + 1] = true;
						break;
				}
				
				if (chunk.Instructions[i].CustomData.WrittenOpcode is OpSuperOperator su && su.SubOpcodes != null)
					for (int j = 0; j < su.SubOpcodes.Length; j++)
						skip[i + j] = true;
			}
			
			int c = 0;
			while (c < chunk.Instructions.Count)
			{
				int targetCount = maxSize;
				OpSuperOperator superOperator = new OpSuperOperator {SubOpcodes = new VOpcode[targetCount]};

				bool d     = true;
				int cutoff = targetCount;

				for (int j = 0; j < targetCount; j++)
					if (c + j > chunk.Instructions.Count - 1 || skip[c + j])
					{
						cutoff = j; 
						d = false;
						break;
					}

				if (!d)
				{
					if (cutoff < minSize)
					{
						c += cutoff + 1;	
						continue;
					}
						
					targetCount = cutoff;	
					superOperator = new OpSuperOperator {SubOpcodes = new VOpcode[targetCount]};
				}
				
				for (int j = 0; j < targetCount; j++)
					superOperator.SubOpcodes[j] =
						chunk.Instructions[c + j].CustomData.Opcode;

				// Keep mutated handlers out of super operators: their permuted
				// register layout must stay self-contained.
				if (superOperator.SubOpcodes.Any(o => o is OpMutated))
				{
					c += targetCount + 1;
					continue;
				}

				results.Add(superOperator);
				c += targetCount + 1;
			}

			foreach (var _c in chunk.Functions)
				results.AddRange(GenerateSuperOperators(_c, maxSize));
			
			return results;
		}

		public void FoldAdditionalSuperOperators(Chunk chunk, List<OpSuperOperator> operators, ref int folded)
		{
			bool[] skip = new bool[chunk.Instructions.Count + 1];
			for (int i = 0; i < chunk.Instructions.Count - 1; i++)
			{
				switch (chunk.Instructions[i].OpCode)
				{
					case Opcode.Closure:
					{
						skip[i] = true;
						for (int j = 0; j < ((Chunk) chunk.Instructions[i].RefOperands[0]).UpvalueCount; j++)
							skip[i + j + 1] = true;
							
						break;
					}

					case Opcode.Eq:
					case Opcode.Lt:
					case Opcode.Le:
					case Opcode.Test:
					case Opcode.TestSet:
					case Opcode.TForLoop:
					case Opcode.SetList:
					case Opcode.LoadBool when chunk.Instructions[i].C != 0:
						skip[i + 1] = true;
						break;

					case Opcode.ForLoop:
					case Opcode.ForPrep:
					case Opcode.Jmp:
						chunk.Instructions[i].UpdateRegisters();
						skip[i + 1] = true;
						skip[i + chunk.Instructions[i].B + 1] = true;
						break;
				}
				
				if (chunk.Instructions[i].CustomData.WrittenOpcode is OpSuperOperator su && su.SubOpcodes != null)
					for (int j = 0; j < su.SubOpcodes.Length; j++)
						skip[i + j] = true;
			}
			
			int c = 0;
			while (c < chunk.Instructions.Count)
			{
				if (skip[c])
				{
					c++;
					continue;
				}

				bool used = false;

				foreach (OpSuperOperator op in operators)
				{
					int targetCount = op.SubOpcodes.Length;
					bool cu = true;
					for (int j = 0; j < targetCount; j++)
					{
						if (c + j > chunk.Instructions.Count - 1 || skip[c + j])
						{
							cu = false;
							break;
						}
					}

					if (!cu)
						continue;


					List<Instruction> taken = chunk.Instructions.Skip(c).Take(targetCount).ToList();
					if (taken.Any(t => t.CustomData?.Opcode is OpMutated))
						continue;

					if (op.IsInstruction(taken))
					{
						for (int j = 0; j < targetCount; j++)
						{
							skip[c + j] = true;
							chunk.Instructions[c + j].CustomData.WrittenOpcode = new OpSuperOperator {VIndex = 0};
						}

						chunk.Instructions[c].CustomData.WrittenOpcode = op;

						used = true;
						break;
					}
				}

				if (!used)
					c++;
				else
					folded++;
			}

			foreach (var _c in chunk.Functions)
				FoldAdditionalSuperOperators(_c, operators, ref folded);
		}
		
		public string GenerateVM(ObfuscationSettings settings, string licenseCheckCode = "")
		{
			List<VOpcode> virtuals = Assembly.GetExecutingAssembly().GetTypes()
			                                 .Where(t => t.IsSubclassOf(typeof(VOpcode)))
			                                 .Select(Activator.CreateInstance)
			                                 .Cast<VOpcode>()
			                                 .Where(t => IsUsed(_context.HeadChunk, t))
			                                 .ToList();

			
			if (settings.Mutate)
			{
				List<OpMutated> muts = GenerateMutations(virtuals).Take(settings.MaxMutations).ToList();
				
				Console.WriteLine("Created " + muts.Count + " mutations.");
				
				HashSet<OpMutated> used = new HashSet<OpMutated>();
				FoldMutations(muts, used, _context.HeadChunk);
				
				Console.WriteLine("Used " + used.Count + " mutations.");
				
				virtuals.AddRange(used);
			}
			
			if (settings.SuperOperators)
			{
				int folded = 0;
				
				int megaMax = RandomSource.Next(40, 101);
				int megaMin = RandomSource.Next(Math.Max(5, megaMax / 2), megaMax);

				var megaOperators = GenerateSuperOperators(_context.HeadChunk, megaMax, megaMin).OrderBy(t => RandomSource.Next(int.MaxValue))
					.Take(settings.MaxMegaSuperOperators).ToList();
				
				Console.WriteLine("Created " + megaOperators.Count + " mega super operators.");
				
				virtuals.AddRange(megaOperators);
				
				FoldAdditionalSuperOperators(_context.HeadChunk, megaOperators, ref folded);
				
				int miniMax = RandomSource.Next(6, 21);
				int miniMin = RandomSource.Next(2, miniMax);

				var miniOperators = GenerateSuperOperators(_context.HeadChunk, miniMax, miniMin).OrderBy(t => RandomSource.Next(int.MaxValue))
					.Take(settings.MaxMiniSuperOperators).ToList();
				
				Console.WriteLine("Created " + miniOperators.Count + " mini super operators.");
				
				virtuals.AddRange(miniOperators);
				
				FoldAdditionalSuperOperators(_context.HeadChunk, miniOperators, ref folded);
				
				Console.WriteLine("Folded " + folded + " instructions into super operators.");
			}
			
			virtuals.Shuffle();
			
			for (int i = 0; i < virtuals.Count; i++)
				virtuals[i].VIndex = i;

			void ValidateChunk(Chunk chunk)
			{
				foreach (Instruction instruction in chunk.Instructions)
				{
					if (instruction.InstructionType == InstructionType.Data)
						continue;

					if (instruction.CustomData?.Opcode == null)
						throw new InvalidOperationException(
							$"No VM handler for {instruction.OpCode} at {chunk.Name}:{instruction.PC}");

					if (instruction.OpCode == Opcode.Closure && instruction.RefOperands[0] is Chunk child)
					{
						int index = chunk.InstructionMap[instruction];
						for (int j = 1; j <= child.UpvalueCount; j++)
						{
							if (index + j >= chunk.Instructions.Count)
								throw new InvalidOperationException("Closure upvalue sequence is truncated.");

							Instruction pseudo = chunk.Instructions[index + j];
							if (pseudo.OpCode != Opcode.Move && pseudo.OpCode != Opcode.GetUpval)
								throw new InvalidOperationException(
									$"Closure upvalue #{j} is {pseudo.OpCode} instead of Move/GetUpval.");

							if (pseudo.CustomData?.Opcode is OpMutated ||
							    pseudo.CustomData?.WrittenOpcode is OpSuperOperator)
								throw new InvalidOperationException(
									$"Closure upvalue #{j} was mutated or folded into a super operator.");
						}
					}
				}

				foreach (Chunk sub in chunk.Functions)
					ValidateChunk(sub);
			}

			ValidateChunk(_context.HeadChunk);

			string envName = NameGenerator.Next("_");
			string keySetup = GenerateKeySetup();

			int checkpointCount = settings.IntegrityCheck
				                      ? Math.Max(1, Math.Min(8, settings.IntegrityCheckpoints))
				                      : 0;

			List<string> crashNames = new List<string>();
			for (int i = 0; i < checkpointCount + 2; i++)
				crashNames.Add(Crash.GenerateName());

			string crashName = crashNames[0];
			string antiHookCapture = settings.AntiHook ? AntiHook.GetCapture() : "";
			string antiHookGuard = settings.AntiHook ? AntiHook.GetGuard(crashName) : "";

			string vm = "";

			void ShuffleChunk(Chunk chunk)
			{
				chunk.Constants.Shuffle();
				chunk.Functions.Shuffle();
				chunk.UpdateMappings();

				foreach (Chunk sub in chunk.Functions)
					ShuffleChunk(sub);
			}

			ShuffleChunk(_context.HeadChunk);

			byte[] bs = new Serializer(_context, settings).SerializeLChunk(_context.HeadChunk);

			string integrityCode = "";
			string loopIntegritySetup = "";
			string loopIntegrityCode = "";

			if (checkpointCount > 0 && bs.Length > 0)
			{
				int sliceLength = Math.Max(1, (bs.Length + checkpointCount - 1) / checkpointCount);

				for (int i = 0; i < checkpointCount; i++)
				{
					int start = i * sliceLength + 1;
					int end = Math.Min(bs.Length, start + sliceLength - 1);
					if (start > end)
						continue;

					int multiplier = RandomSource.Next(1, 128) * 2 + 1;
					int addend = RandomSource.Next(1, 256);
					long expected = VMIntegrityCheck.ComputeChecksum(bs, start, end, multiplier, addend);
					string checkCrash = crashNames[2 + i % (crashNames.Count - 2)];

					integrityCode += VMIntegrityCheck.GetChecksumCheck("ByteString", checkCrash, expected,
						start, end, multiplier, addend);
				}

				string counter = NameGenerator.Next("_");
				int interval = RandomSource.Next(257, 1025);
				List<Tuple<int, int>> samples = new List<Tuple<int, int>>();
				HashSet<int> positions = new HashSet<int>();

				int sampleCount = Math.Min(4, bs.Length);
				while (samples.Count < sampleCount)
				{
					int position = RandomSource.Next(1, bs.Length + 1);
					if (positions.Add(position))
						samples.Add(Tuple.Create(position, (int) bs[position - 1]));
				}

				loopIntegritySetup = $"local {counter} = 0;";
				loopIntegrityCode = VMIntegrityCheck.GetLoopCheck("ByteString",
					crashNames[crashNames.Count - 1], counter, samples, interval);
			}
			
			vm += @"
local Byte         = string.byte;
local Char         = string.char;
local Sub          = string.sub;
local Concat       = table.concat;
local Insert       = table.insert;
local LDExp        = math.ldexp;
local GetFEnv      = getfenv or function() return _ENV end;
local Setmetatable = setmetatable;
local Select       = select;

local Unpack = unpack or table.unpack;
local ToNumber = tonumber;";

			vm += "\nlocal " + envName + " = GetFEnv();\n";
			vm += antiHookCapture;
			foreach (string name in crashNames.Distinct())
				vm += Crash.GetCode(name) + "\n";

			if (settings.BytecodeCompress)
			{
				List<int> compressed = Compress(bs);
				int width = Base36Width(compressed);

				vm += "local function decompress(b)local c,d,e=\"\",\"\",{}local f=256;local g={}for h=0,f-1 do g[h]=Char(h)end;local i=1;local w=" + width + ";local function k()local m=ToNumber(Sub(b,i,i+w-1),36)i=i+w;return m end;c=Char(k())e[1]=c;while i<=#b do local n=k()if g[n]then d=g[n]else d=c..Sub(c, 1,1)end;g[f]=c..Sub(d, 1,1)e[#e+1],c,f=d,d,f+1 end;return table.concat(e)end;";
				vm += "local ByteString=decompress('" + FixedBase36(compressed, width) + "');\n";
			}
			else
			{
				vm += "ByteString='";

				StringBuilder sb = new StringBuilder();
				foreach (byte b in bs)
				{
					sb.Append('\\');
					sb.Append(b);
				}

				vm += sb + "';\n";
			}

			vm += integrityCode;

			int maxConstants = 0;

			void ComputeConstants(Chunk c)
			{
				if (c.Constants.Count > maxConstants)
					maxConstants = c.Constants.Count;
				
				foreach (Chunk _c in c.Functions)
					ComputeConstants(_c);
			}
			
			ComputeConstants(_context.HeadChunk);

			vm += VMStrings.VMP1
				.Replace("XOR_KEY_SETUP", keySetup)
				.Replace("CONST_BOOL", _context.ConstantMapping[1].ToString())
				.Replace("CONST_FLOAT", _context.ConstantMapping[2].ToString())
				.Replace("CONST_STRING", _context.ConstantMapping[3].ToString());
			
			for (int i = 0; i < (int) ChunkStep.StepCount; i++)
			{
				switch (_context.ChunkSteps[i])
				{
					case ChunkStep.ParameterCount:
						vm += "Chunk[3] = gBits8();";
						break;
					case ChunkStep.Instructions:
						vm +=
							$@"for Idx=1,gBits32() do 
									local Descriptor = gBits8();
									if (gBit(Descriptor, {_context.DescriptorDataStart}, {_context.DescriptorDataEnd}) == 0) then
										local Type = gBit(Descriptor, {_context.DescriptorTypeStart}, {_context.DescriptorTypeEnd});
										local Mask = gBit(Descriptor, {_context.DescriptorMaskStart}, {_context.DescriptorMaskEnd});
										
										local Inst = {{}};
										Inst[OP_ENUM] = ((gBits16() - {_context.EnumOffset}) % 65536 * {_context.EnumInverse}) % 65536;
										if Inst[OP_ENUM] > MAXENUM then CRASH_CALL end;
										Inst[OP_A] = gBits16();
	
										if (Type == {_context.InstructionTypeMapping[0]}) then 
											Inst[OP_B] = gBits16(); 
											Inst[OP_C] = gBits16();
										elseif(Type=={_context.InstructionTypeMapping[1]}) then 
											Inst[OP_B] = gBits32();
										elseif(Type=={_context.InstructionTypeMapping[2]}) then 
											Inst[OP_B] = gBits32() - {_context.AsBxBias}
										elseif(Type=={_context.InstructionTypeMapping[3]}) then 
											Inst[OP_B] = gBits32() - {_context.AsBxBias}
											Inst[OP_C] = gBits16();
										end;
	
										if (gBit(Mask, 1, 1) == 1) then Inst[OP_A] = Consts[Inst[OP_A]] end
										if (gBit(Mask, 2, 2) == 1) then Inst[OP_B] = Consts[Inst[OP_B]] end
										if (gBit(Mask, 3, 3) == 1) then Inst[OP_C] = Consts[Inst[OP_C]] end
										
										Instrs[Idx] = Inst;
									end
								end;";
						break;
					case ChunkStep.Functions:
						vm += "for Idx=1,gBits32() do Functions[Idx-1]=Deserialize();end;";
						break;
					case ChunkStep.LineInfo:
						if (settings.PreserveLineInfo)
							vm += "for Idx=1,gBits32() do Lines[Idx]=gBits32();end;";
						break;
				}
			}

			vm += "return Chunk;end;";
			vm += settings.PreserveLineInfo ? VMStrings.VMP2_LI : VMStrings.VMP2;

			int maxFunc = 0;

			void ComputeFuncs(Chunk c)
			{
				if (c.Functions.Count > maxFunc)
					maxFunc = c.Functions.Count;
				
				foreach (Chunk _c in c.Functions)
					ComputeFuncs(_c);
			}
			
			ComputeFuncs(_context.HeadChunk);

			int maxInstrs = 0;

			void ComputeInstrs(Chunk c)
			{
				if (c.Instructions.Count > maxInstrs)
					maxInstrs = c.Instructions.Count;
				
				foreach (Chunk _c in c.Functions)
					ComputeInstrs(_c);
			}
			
			ComputeInstrs(_context.HeadChunk);
			
			string GetStr(List<int> opcodes)
			{
				string str = "";

				string Handler(VOpcode opcode)
				{
					string generated = opcode.GetObfuscated(_context);
					return opcode is OpSuperOperator ? generated : HandlerMorpher.Morph(generated);
				}

				string TwoOpcodeDispatch(int first, int second)
				{
					string result = $"if Enum == {virtuals[first].VIndex} then {Handler(virtuals[first])}";

					// Occasionally add a decoy branch for an opcode that the
					// surrounding dispatch tree can never route here. It never
					// executes but gives a pattern matcher a false positive.
					int decoy = -1;
					if (RandomSource.Next(3) == 0)
					{
						for (int attempt = 0; attempt < 32; attempt++)
						{
							int candidate = RandomSource.Next(virtuals.Count);
							if (candidate != first && candidate != second &&
							    !(virtuals[candidate] is OpSuperOperator))
							{
								decoy = candidate;
								break;
							}
						}
					}

					if (decoy >= 0)
						result += $"elseif Enum == {virtuals[decoy].VIndex} then {Handler(virtuals[decoy])}";

					result += $"else {Handler(virtuals[second])}end;";
					return result;
				}
				
				if (opcodes.Count == 1)
					str += Handler(virtuals[opcodes[0]]);

				else if (opcodes.Count == 2 && RandomSource.Next(2) == 0)
				{
					str += RandomSource.Next(2) == 0
						       ? TwoOpcodeDispatch(opcodes[0], opcodes[1])
						       : TwoOpcodeDispatch(opcodes[1], opcodes[0]);
				}
				else
				{
					List<int> ordered = opcodes.OrderBy(o => o).ToList();

					if (RandomSource.Next(4) == 0)
					{
						int pick = ordered[RandomSource.Next(ordered.Count)];
						List<int> rest = ordered.Where(o => o != pick).ToList();

						str +=
							$"if Enum == {virtuals[pick].VIndex} then {GetStr(new List<int> {pick})} else {GetStr(rest)} end;";
					}
					else
					{
						int split = RandomSource.Next(1, ordered.Count);
						List<int> lower = ordered.Take(split).ToList();
						List<int> upper = ordered.Skip(split).ToList();
						int boundary = ordered[split - 1];

						switch (RandomSource.Next(4))
						{
							case 0:
								str += $"if Enum <= {boundary} then {GetStr(lower)} else {GetStr(upper)} end;";
								break;
							case 1:
								str += $"if Enum > {boundary} then {GetStr(upper)} else {GetStr(lower)} end;";
								break;
							case 2:
								str += $"if Enum < {ordered[split]} then {GetStr(lower)} else {GetStr(upper)} end;";
								break;
							default:
								str += $"if Enum >= {ordered[split]} then {GetStr(upper)} else {GetStr(lower)} end;";
								break;
						}
					}
				}

				return str;
			}

			vm += GetStr(Enumerable.Range(0, virtuals.Count).ToList());
			vm += settings.PreserveLineInfo ? VMStrings.VMP3_LI : VMStrings.VMP3;

			vm = vm.Replace("OP_ENUM", _context.SlotMapping[0].ToString())
				.Replace("OP_A", _context.SlotMapping[1].ToString())
				.Replace("OP_B", _context.SlotMapping[2].ToString())
				.Replace("OP_C", _context.SlotMapping[3].ToString())
				.Replace("MAXENUM", (virtuals.Count - 1).ToString())
				.Replace("CRASH_CALL", crashName + "()")
				.Replace("SETFENV_GUARD", settings.AntiSetfenv ? SetFenv.GetGuard(envName, crashName) : "")
				.Replace("ANTIHOOK_GUARD", antiHookGuard)
				.Replace("LOOP_INTEGRITY_SETUP", loopIntegritySetup)
				.Replace("LOOP_INTEGRITY", loopIntegrityCode)
				.Replace("LICENSE_STUB", licenseCheckCode ?? "");

			if (Environment.GetEnvironmentVariable("IB_NO_MANGLE") != "1")
				vm = VMNameMangler.Mangle(vm);
			
			return vm;
		}

		private string GenerateKeySetup()
		{
			return $@"
local K1 = Char({string.Join(", ", _context.XorKeyA)});
local K2 = Char({string.Join(", ", _context.XorKeyB)});
local XPos, XState = 0, {_context.XorSeed};
local function NextKey()
	XPos = XPos + 1;
	XState = (XState + Byte(K1, (XPos - 1) % #K1 + 1)) % 256;
	local K = BitXOR(XState, Byte(K2, (XPos - 1) % #K2 + 1));
	return BitXOR(K, (XPos * {_context.XorMul} + {_context.XorAdd}) % 256);
end;";
		}
	}
}
