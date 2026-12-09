using System;
using System.Collections.Generic;
using System.Linq;
using IronBrew2.Bytecode_Library.Bytecode;
using IronBrew2.Bytecode_Library.IR;
using IronBrew2.Obfuscator;

namespace IronBrew2.Luau
{
	/// <summary>
	/// Lowers Luau bytecode into the Lua 5.1 IR consumed by the VM generator.
	/// Only a documented subset is supported; unsupported opcodes raise a
	/// descriptive exception instead of producing a broken chunk.
	/// </summary>
	public class LuauTranslator
	{
		private readonly LuauBytecodeFile _file;
		private readonly ObfuscationSettings _settings;
		private Chunk[] _chunks;

		public LuauTranslator(LuauBytecodeFile file, ObfuscationSettings settings)
		{
			_file = file;
			_settings = settings;
		}

		public Chunk Translate()
		{
			_chunks = new Chunk[_file.Protos.Count];

			for (int i = 0; i < _file.Protos.Count; i++)
			{
				LuauProto proto = _file.Protos[i];
				_chunks[i] = new Chunk
				{
					Name = proto.DebugName ?? "",
					Line = proto.LineDefined,
					LastLine = 0,
					UpvalueCount = (byte) proto.NumUpvalues,
					ParameterCount = (byte) proto.NumParams,
					VarargFlag = (byte) (proto.IsVararg ? 1 : 0),
					StackSize = (byte) Math.Min(255, proto.MaxStackSize + 4),
					Instructions = new List<Instruction>(),
					Constants = new List<Constant>(),
					Functions = new List<Chunk>(),
					Upvalues = new List<string>()
				};
			}

			for (int i = 0; i < _file.Protos.Count; i++)
				foreach (int child in _file.Protos[i].ChildProtos)
					_chunks[i].Functions.Add(_chunks[child]);

			for (int i = 0; i < _file.Protos.Count; i++)
				TranslateProto(_file.Protos[i], _chunks[i]);

			// Luau protos can be referenced from several parents. The Lua 5.1 IR
			// (and the serializer) assumes a tree where every instruction object
			// appears exactly once, so materialize a unique copy per occurrence.
			return CloneTree(_chunks[_file.MainProtoId]);
		}

		private static Chunk CloneTree(Chunk source)
		{
			Chunk copy = new Chunk
			{
				Name = source.Name,
				Line = source.Line,
				LastLine = source.LastLine,
				UpvalueCount = source.UpvalueCount,
				ParameterCount = source.ParameterCount,
				VarargFlag = source.VarargFlag,
				StackSize = source.StackSize,
				CurrentOffset = source.CurrentOffset,
				CurrentParamOffset = source.CurrentParamOffset,
				Instructions = new List<Instruction>(),
				Constants = new List<Constant>(),
				Functions = new List<Chunk>(),
				Upvalues = new List<string>(source.Upvalues)
			};

			Dictionary<Instruction, Instruction> instructionMap = new Dictionary<Instruction, Instruction>();
			Dictionary<Constant, Constant> constantMap = new Dictionary<Constant, Constant>();
			Dictionary<Chunk, Chunk> functionMap = new Dictionary<Chunk, Chunk>();

			foreach (Constant constant in source.Constants)
			{
				Constant clone = new Constant(constant);
				constantMap[constant] = clone;
				copy.Constants.Add(clone);
			}

			foreach (Instruction instruction in source.Instructions)
			{
				Instruction clone = new Instruction(instruction);
				clone.Chunk = copy;
				instructionMap[instruction] = clone;
				copy.Instructions.Add(clone);
			}

			foreach (Chunk function in source.Functions)
			{
				Chunk clone = CloneTree(function);
				functionMap[function] = clone;
				copy.Functions.Add(clone);
			}

			foreach (Instruction instruction in copy.Instructions)
			{
				for (int i = 0; i < instruction.RefOperands.Length; i++)
				{
					object operand = instruction.RefOperands[i];

					if (operand is Instruction oldInstruction && instructionMap.TryGetValue(oldInstruction, out Instruction newInstruction))
						instruction.RefOperands[i] = newInstruction;
					else if (operand is Constant oldConstant && constantMap.TryGetValue(oldConstant, out Constant newConstant))
						instruction.RefOperands[i] = newConstant;
					else if (operand is Chunk oldFunction && functionMap.TryGetValue(oldFunction, out Chunk newFunction))
						instruction.RefOperands[i] = newFunction;
				}

				instruction.BackReferences.Clear();
			}

			foreach (Constant constant in copy.Constants)
				constant.BackReferences.Clear();

			copy.UpdateMappings();
			foreach (Instruction instruction in copy.Instructions)
				instruction.UpdateRegisters();

			return copy;
		}

		private static int OpLength(LuauOpcode op)
		{
			switch (op)
			{
				case LuauOpcode.GetGlobal:
				case LuauOpcode.SetGlobal:
				case LuauOpcode.GetImport:
				case LuauOpcode.GetTableKs:
				case LuauOpcode.SetTableKs:
				case LuauOpcode.NameCall:
				case LuauOpcode.JumpIfEq:
				case LuauOpcode.JumpIfLe:
				case LuauOpcode.JumpIfLt:
				case LuauOpcode.JumpIfNotEq:
				case LuauOpcode.JumpIfNotLe:
				case LuauOpcode.JumpIfNotLt:
				case LuauOpcode.NewTable:
				case LuauOpcode.SetList:
				case LuauOpcode.ForGLoop:
				case LuauOpcode.LoadKx:
				case LuauOpcode.FastCall2:
				case LuauOpcode.FastCall2K:
				case LuauOpcode.FastCall3:
				case LuauOpcode.JumpXEqKNil:
				case LuauOpcode.JumpXEqKB:
				case LuauOpcode.JumpXEqKN:
				case LuauOpcode.JumpXEqKS:
				case LuauOpcode.GetUdataKs:
				case LuauOpcode.SetUdataKs:
				case LuauOpcode.NameCallUdata:
				case LuauOpcode.NewClassMember:
				case LuauOpcode.CallFB:
				case LuauOpcode.CmpProto:
				case LuauOpcode.NewClass:
				case LuauOpcode.Construct:
				case LuauOpcode.GetPrivateField:
				case LuauOpcode.SetPrivateField:
					return 2;
				default:
					return 1;
			}
		}

		private static int SignExtend16(int value) => (short) value;

		private static int SignExtend24(int value)
		{
			value &= 0xFFFFFF;
			if ((value & 0x800000) != 0)
				value |= unchecked((int) 0xFF000000);

			return value;
		}

		private static Constant AddConstant(Chunk chunk, ConstantType type, object data)
		{
			Constant constant = new Constant {Type = type, Data = data};
			chunk.Constants.Add(constant);
			return constant;
		}

		private static Constant NumberConstant(Chunk chunk, double value)
		{
			Constant existing = chunk.Constants.FirstOrDefault(c => c.Type == ConstantType.Number &&
			                                                       (double) c.Data == value);
			return existing ?? AddConstant(chunk, ConstantType.Number, value);
		}

		private Constant[] BuildConstants(LuauProto proto, Chunk chunk)
		{
			Constant[] map = new Constant[proto.Constants.Count];

			for (int i = 0; i < proto.Constants.Count; i++)
			{
				LuauConstant constant = proto.Constants[i];
				switch (constant.Tag)
				{
					case LuauConstantTag.Nil:
						map[i] = AddConstant(chunk, ConstantType.Nil, null);
						break;
					case LuauConstantTag.Boolean:
						map[i] = AddConstant(chunk, ConstantType.Boolean, constant.Boolean);
						break;
					case LuauConstantTag.Number:
						map[i] = AddConstant(chunk, ConstantType.Number, constant.Number);
						break;
					case LuauConstantTag.String:
						map[i] = AddConstant(chunk, ConstantType.String, constant.String);
						break;
					default:
						map[i] = null; // resolved contextually (import/table/closure)
						break;
				}
			}

			return map;
		}

		private void TranslateProto(LuauProto proto, Chunk chunk)
		{
			Constant[] constants = BuildConstants(proto, chunk);
			List<Instruction> code = chunk.Instructions;
			Instruction[] pcMap = new Instruction[proto.Code.Count];
			List<Tuple<Instruction, int>> patches = new List<Tuple<Instruction, int>>();

			int keyScratch = proto.MaxStackSize + 1;
			int scratch1 = proto.MaxStackSize + 2;
			int scratch2 = proto.MaxStackSize + 3;

			if (scratch2 > 254)
				throw new NotSupportedException("Luau function uses too many registers to lower safely.");

			Instruction Emit(Opcode op)
			{
				Instruction instruction = new Instruction(chunk, op);
				code.Add(instruction);
				return instruction;
			}

			Instruction EmitMove(int a, int b)
			{
				Instruction instruction = Emit(Opcode.Move);
				instruction.A = a;
				instruction.B = b;
				return instruction;
			}

			Instruction EmitLoad(Constant constant, int register)
			{
				if (constant == null)
					throw new NotSupportedException("Cannot materialize an unresolved constant.");

				Instruction instruction = Emit(Opcode.LoadConst);
				instruction.A = register;
				instruction.RefOperands[0] = constant;
				return instruction;
			}

			Instruction EmitJump(int targetPc)
			{
				Instruction instruction = Emit(Opcode.Jmp);
				patches.Add(Tuple.Create(instruction, targetPc));
				return instruction;
			}

			Instruction EmitBinary(Opcode op, int a, int b, int c)
			{
				Instruction instruction = Emit(op);
				instruction.A = a;
				instruction.B = b;
				instruction.C = c;
				return instruction;
			}

			Instruction EmitBinaryConst(Opcode op, int a, int b, Constant constant)
			{
				Instruction instruction = Emit(op);
				instruction.A = a;
				instruction.B = b;
				instruction.C = 256; // select the constant-aware variant before UpdateRegisters
				instruction.RefOperands[1] = constant;
				return instruction;
			}

			Instruction EmitRegisterCompare(Opcode op, int b, int c)
			{
				Instruction instruction = Emit(op);
				instruction.A = 0;
				instruction.B = b;
				instruction.C = c;
				return instruction;
			}

			Instruction EmitCompareConst(Opcode op, int reg, Constant constant)
			{
				Instruction instruction = Emit(op);
				instruction.A = 0;
				instruction.B = reg;
				instruction.C = 256;
				instruction.RefOperands[1] = constant;
				return instruction;
			}

			void EmitCompareJump(Opcode op, int regA, int regB, bool jumpWhenFalse, int targetPc, int continuePc)
			{
				EmitRegisterCompare(op, regA, regB);

				if (jumpWhenFalse)
					EmitJump(targetPc);
				else
				{
					EmitJump(continuePc);
					EmitJump(targetPc);
				}
			}

			void EmitCompareConstJump(Opcode op, int regA, Constant constant, bool jumpWhenFalse, int targetPc, int continuePc)
			{
				EmitCompareConst(op, regA, constant);

				if (jumpWhenFalse)
					EmitJump(targetPc);
				else
				{
					EmitJump(continuePc);
					EmitJump(targetPc);
				}
			}

			void EmitLogical(bool isAnd, int a, int b, int cRegister, Constant cConstant, int nextPc)
			{
				EmitMove(a, b);

				Instruction test = Emit(Opcode.Test);
				test.A = b;
				test.C = isAnd ? 0 : 1;

				EmitJump(nextPc);

				if (cConstant != null)
					EmitLoad(cConstant, a);
				else
					EmitMove(a, cRegister);
			}

			void EmitForNPrep(int a, int exitPc, int bodyPc)
			{
				Constant zero = NumberConstant(chunk, 0);

				// step < 0 ?
				EmitCompareConst(Opcode.Lt, a + 1, zero);
				Instruction positive = Emit(Opcode.Jmp);

				// negative step: valid while limit <= index
				EmitRegisterCompare(Opcode.Le, a, a + 2);
				EmitJump(exitPc);
				EmitJump(bodyPc);

				// positive step: valid while index <= limit
				Instruction positiveCheck = EmitRegisterCompare(Opcode.Le, a + 2, a);
				positive.RefOperands[0] = positiveCheck;
				EmitJump(exitPc);
			}

			void EmitForNLoop(int a, int bodyPc, int exitPc)
			{
				Constant zero = NumberConstant(chunk, 0);

				EmitBinary(Opcode.Add, a + 2, a + 2, a + 1); // index = index + step

				EmitCompareConst(Opcode.Lt, a + 1, zero);
				Instruction positive = Emit(Opcode.Jmp);

				// negative step
				EmitRegisterCompare(Opcode.Lt, a + 2, a);
				EmitJump(bodyPc);
				EmitJump(exitPc);

				// positive step
				Instruction positiveCheck = EmitRegisterCompare(Opcode.Lt, a, a + 2);
				positive.RefOperands[0] = positiveCheck;
				EmitJump(bodyPc);
				EmitJump(exitPc);
			}

			void EmitImport(int target, uint id)
			{
				int count = (int) (id >> 30);
				int id0 = (int) (id >> 20) & 1023;
				int id1 = (int) (id >> 10) & 1023;
				int id2 = (int) id & 1023;

				if (count <= 0)
				{
					Instruction nil = Emit(Opcode.LoadNil);
					nil.A = target;
					nil.B = target;
					return;
				}

				Instruction global = Emit(Opcode.GetGlobal);
				global.A = target;
				global.RefOperands[0] = constants[id0];

				if (count >= 2)
					EmitTableLookup(target, constants[id1]);

				if (count >= 3)
					EmitTableLookup(target, constants[id2]);
			}

			void EmitTableLookup(int register, Constant key)
			{
				Instruction instruction = Emit(Opcode.GetTable);
				instruction.A = register;
				instruction.B = register;
				instruction.C = 256;
				instruction.RefOperands[1] = key;
			}

			void EmitDupTable(int a, int constantIndex)
			{
				LuauConstant constant = proto.Constants[constantIndex];

				Instruction table = Emit(Opcode.NewTable);
				table.A = a;

				if (constant.Tag == LuauConstantTag.TableWithConstants)
				{
					foreach (var pair in constant.TablePairs)
					{
						Constant key = constants[pair.Item1];
						if (key == null)
							throw new NotSupportedException("DUPTable uses an unresolved key constant.");

						EmitLoad(key, keyScratch);

						if (pair.Item2 < 0)
							continue;

						Constant value = constants[pair.Item2];
						if (value == null)
							throw new NotSupportedException("DUPTable uses an unresolved value constant.");

						EmitLoad(value, scratch2);
						EmitBinary(Opcode.SetTable, a, keyScratch, scratch2);
					}
				}
				else if (constant.Tag == LuauConstantTag.Table)
				{
					foreach (int keyIndex in constant.TableKeys)
					{
						Constant key = constants[keyIndex];
						if (key == null)
							throw new NotSupportedException("DUPTable uses an unresolved key constant.");

						EmitLoad(key, keyScratch);
						EmitLoad(NumberConstant(chunk, 0), scratch2);
						EmitBinary(Opcode.SetTable, a, keyScratch, scratch2);
					}
				}
				else
				{
					throw new NotSupportedException("DUPTable constant is not a table.");
				}
			}

			void EmitSetList(int a, int b, int c, int aux)
			{
				if (c == 0)
				{
					Instruction instruction = Emit(Opcode.SetList);
					instruction.A = a;
					instruction.B = 0;
					instruction.C = 1;
					return;
				}

				int count = c - 1;
				for (int i = 0; i < count; i++)
				{
					EmitLoad(NumberConstant(chunk, aux + i), keyScratch);
					EmitBinary(Opcode.SetTable, a, keyScratch, b + i);
				}
			}

			void EmitFloorDiv(int a, int bRegister, Constant divisorConstant, int cRegister)
			{
				Instruction global = Emit(Opcode.GetGlobal);
				global.A = keyScratch;
				global.RefOperands[0] = AddConstant(chunk, ConstantType.String, "math");

				Instruction floor = Emit(Opcode.GetTable);
				floor.A = keyScratch;
				floor.B = keyScratch;
				floor.C = 256;
				floor.RefOperands[1] = AddConstant(chunk, ConstantType.String, "floor");

				if (divisorConstant != null)
					EmitBinaryConst(Opcode.Div, scratch1, bRegister, divisorConstant);
				else
					EmitBinary(Opcode.Div, scratch1, bRegister, cRegister);

				Instruction call = Emit(Opcode.Call);
				call.A = keyScratch;
				call.B = 2;
				call.C = 2;

				EmitMove(a, keyScratch);
			}

			int EmitClosure(int a, int childProtoId, int nextPc)
			{
				Chunk child = _chunks[childProtoId];

				if (!chunk.Functions.Contains(child))
					throw new InvalidOperationException(
						$"Closure proto {childProtoId} is not a child of proto {proto.Id} (children: {string.Join(",", proto.ChildProtos)}).");

				List<Tuple<int, int>> captures = new List<Tuple<int, int>>();
				int scan = nextPc;

				while (scan < proto.Code.Count &&
				       (LuauOpcode) (proto.Code[scan] & 0xFF) == LuauOpcode.Capture)
				{
					uint word = proto.Code[scan];
					captures.Add(Tuple.Create((int) ((word >> 8) & 0xFF), (int) ((word >> 16) & 0xFF)));
					scan++;
				}

				Instruction closure = Emit(Opcode.Closure);
				closure.A = a;
				closure.RefOperands[0] = child;

				foreach (var capture in captures)
				{
					if (capture.Item1 == 2) // LCT_UPVAL
					{
						Instruction upvalue = Emit(Opcode.GetUpval);
						upvalue.B = capture.Item2;
					}
					else // LCT_VAL / LCT_REF
					{
						Instruction move = Emit(Opcode.Move);
						move.B = capture.Item2;
					}
				}

				return scan;
			}

			for (int pc = 0; pc < proto.Code.Count;)
			{
				uint word = proto.Code[pc];
				LuauOpcode op = (LuauOpcode) (word & 0xFF);
				int A = (int) ((word >> 8) & 0xFF);
				int B = (int) ((word >> 16) & 0xFF);
				int C = (int) (word >> 24);
				int D = (int) (word >> 16);
				int AUX = OpLength(op) == 2 ? (int) proto.Code[pc + 1] : 0;
				int nextPc = pc + OpLength(op);

				int first = code.Count;

				switch (op)
				{
					case LuauOpcode.Nop:
					case LuauOpcode.Break:
					case LuauOpcode.Coverage:
					case LuauOpcode.FastCall:
					case LuauOpcode.FastCall1:
					case LuauOpcode.FastCall2:
					case LuauOpcode.FastCall2K:
					case LuauOpcode.FastCall3:
					case LuauOpcode.PrepVarArgs:
						EmitMove(0, 0);
						break;

					case LuauOpcode.GetVarArgs:
					{
						Instruction instruction = Emit(Opcode.VarArg);
						instruction.A = A;
						instruction.B = B == 0 ? 0 : B - 1;
						break;
					}

					case LuauOpcode.LoadNil:
					{
						Instruction instruction = Emit(Opcode.LoadNil);
						instruction.A = A;
						instruction.B = A;
						break;
					}

					case LuauOpcode.LoadB:
					{
						Instruction instruction = Emit(Opcode.LoadBool);
						instruction.A = A;
						instruction.B = B;
						instruction.C = C;
						break;
					}

					case LuauOpcode.LoadN:
						EmitLoad(NumberConstant(chunk, (short) D), A);
						break;

					case LuauOpcode.LoadK:
						EmitLoad(constants[D], A);
						break;

					case LuauOpcode.LoadKx:
						EmitLoad(constants[AUX], A);
						break;

					case LuauOpcode.Move:
						EmitMove(A, B);
						break;

					case LuauOpcode.GetGlobal:
					{
						Instruction instruction = Emit(Opcode.GetGlobal);
						instruction.A = A;
						instruction.RefOperands[0] = constants[AUX];
						break;
					}

					case LuauOpcode.SetGlobal:
					{
						Instruction instruction = Emit(Opcode.SetGlobal);
						instruction.A = A;
						instruction.RefOperands[0] = constants[AUX];
						break;
					}

					case LuauOpcode.GetUpval:
					case LuauOpcode.SetUpval:
					{
						Instruction instruction = Emit(op == LuauOpcode.GetUpval ? Opcode.GetUpval : Opcode.SetUpval);
						instruction.A = A;
						instruction.B = B;
						break;
					}

					case LuauOpcode.CloseUpvals:
					{
						Instruction instruction = Emit(Opcode.Close);
						instruction.A = A;
						break;
					}

					case LuauOpcode.GetImport:
						EmitImport(A, (uint) AUX);
						break;

					case LuauOpcode.GetTable:
						EmitBinary(Opcode.GetTable, A, B, C);
						break;

					case LuauOpcode.SetTable:
						EmitBinary(Opcode.SetTable, B, C, A);
						break;

					case LuauOpcode.GetTableKs:
					{
						Instruction instruction = Emit(Opcode.GetTable);
						instruction.A = A;
						instruction.B = B;
						instruction.C = 256;
						instruction.RefOperands[1] = constants[AUX];
						break;
					}

					case LuauOpcode.SetTableKs:
					{
						Instruction instruction = Emit(Opcode.SetTable);
						instruction.A = B;
						instruction.B = 256;
						instruction.C = A;
						instruction.RefOperands[0] = constants[AUX];
						break;
					}

					case LuauOpcode.GetTableN:
						EmitLoad(NumberConstant(chunk, C + 1), scratch1);
						EmitBinary(Opcode.GetTable, A, B, scratch1);
						break;

					case LuauOpcode.SetTableN:
						EmitLoad(NumberConstant(chunk, C + 1), scratch1);
						EmitBinary(Opcode.SetTable, B, scratch1, A);
						break;

					case LuauOpcode.NewTable:
					{
						Instruction instruction = Emit(Opcode.NewTable);
						instruction.A = A;
						break;
					}

					case LuauOpcode.DupTable:
						EmitDupTable(A, D);
						break;

					case LuauOpcode.SetList:
						EmitSetList(A, B, C, AUX);
						break;

					case LuauOpcode.NewClosure:
						nextPc = EmitClosure(A, proto.ChildProtos[D], nextPc);
						break;

					case LuauOpcode.DupClosure:
					{
						LuauConstant closure = proto.Constants[D];
						if (closure.Tag != LuauConstantTag.Closure)
							throw new NotSupportedException("DUPCLOSURE constant is not a closure.");

						nextPc = EmitClosure(A, closure.ClosureId, nextPc);
						break;
					}

					case LuauOpcode.NameCall:
					{
						Instruction instruction = Emit(Opcode.Self);
						instruction.A = A;
						instruction.B = B;
						instruction.C = 256;
						instruction.RefOperands[1] = constants[AUX];
						break;
					}

					case LuauOpcode.Call:
					case LuauOpcode.CallFB:
					{
						Instruction instruction = Emit(Opcode.Call);
						instruction.A = A;
						instruction.B = B;
						instruction.C = C;
						break;
					}

					case LuauOpcode.Return:
					{
						Instruction instruction = Emit(Opcode.Return);
						instruction.A = A;
						instruction.B = B;
						break;
					}

					case LuauOpcode.Jump:
					case LuauOpcode.JumpBack:
						EmitJump(nextPc + SignExtend16(D));
						break;

					case LuauOpcode.JumpX:
						EmitJump(nextPc + SignExtend24((int) word >> 8));
						break;

					case LuauOpcode.JumpIf:
					case LuauOpcode.JumpIfNot:
					{
						Instruction test = Emit(Opcode.Test);
						test.A = A;
						test.C = op == LuauOpcode.JumpIf ? 1 : 0;
						EmitJump(nextPc + SignExtend16(D));
						break;
					}

					case LuauOpcode.JumpIfEq:
						EmitCompareJump(Opcode.Eq, A, AUX, false, pc + 1 + SignExtend16(D), nextPc);
						break;

					case LuauOpcode.JumpIfNotEq:
						EmitCompareJump(Opcode.Eq, A, AUX, true, pc + 1 + SignExtend16(D), nextPc);
						break;

					case LuauOpcode.JumpIfLt:
						EmitCompareJump(Opcode.Lt, A, AUX, false, pc + 1 + SignExtend16(D), nextPc);
						break;

					case LuauOpcode.JumpIfLe:
						EmitCompareJump(Opcode.Le, A, AUX, false, pc + 1 + SignExtend16(D), nextPc);
						break;

					case LuauOpcode.JumpIfNotLt:
						EmitCompareJump(Opcode.Lt, A, AUX, true, pc + 1 + SignExtend16(D), nextPc);
						break;

					case LuauOpcode.JumpIfNotLe:
						EmitCompareJump(Opcode.Le, A, AUX, true, pc + 1 + SignExtend16(D), nextPc);
						break;

					case LuauOpcode.JumpXEqKNil:
						EmitCompareConstJump(Opcode.Eq, A, AddConstant(chunk, ConstantType.Nil, null),
							(AUX >> 31) != 0, pc + 1 + SignExtend16(D), nextPc);
						break;

					case LuauOpcode.JumpXEqKB:
						EmitCompareConstJump(Opcode.Eq, A, AddConstant(chunk, ConstantType.Boolean, (AUX & 1) != 0),
							(AUX >> 31) != 0, pc + 1 + SignExtend16(D), nextPc);
						break;

					case LuauOpcode.JumpXEqKN:
					case LuauOpcode.JumpXEqKS:
						EmitCompareConstJump(Opcode.Eq, A, constants[AUX & 0xFFFFFF],
							(AUX >> 31) != 0, pc + 1 + SignExtend16(D), nextPc);
						break;

					case LuauOpcode.Add:
					case LuauOpcode.Sub:
					case LuauOpcode.Mul:
					case LuauOpcode.Div:
					case LuauOpcode.Mod:
					case LuauOpcode.Pow:
						EmitBinary(ToOpcode(op), A, B, C);
						break;

					case LuauOpcode.AddK:
					case LuauOpcode.SubK:
					case LuauOpcode.MulK:
					case LuauOpcode.DivK:
					case LuauOpcode.ModK:
					case LuauOpcode.PowK:
						EmitBinaryConst(ToOpcode(op), A, B, constants[C]);
						break;

					case LuauOpcode.SubRk:
					case LuauOpcode.DivRk:
					{
						Instruction instruction = Emit(op == LuauOpcode.SubRk ? Opcode.Sub : Opcode.Div);
						instruction.A = A;
						instruction.B = 256;
						instruction.C = C;
						instruction.RefOperands[0] = constants[B];
						break;
					}

					case LuauOpcode.And:
					case LuauOpcode.Or:
						EmitLogical(op == LuauOpcode.And, A, B, C, null, nextPc);
						break;

					case LuauOpcode.AndK:
					case LuauOpcode.OrK:
						EmitLogical(op == LuauOpcode.AndK, A, B, -1, constants[C], nextPc);
						break;

					case LuauOpcode.Concat:
						EmitBinary(Opcode.Concat, A, B, C);
						break;

					case LuauOpcode.Not:
					{
						Instruction instruction = Emit(Opcode.Not);
						instruction.A = A;
						instruction.B = B;
						break;
					}

					case LuauOpcode.Minus:
					{
						Instruction instruction = Emit(Opcode.Unm);
						instruction.A = A;
						instruction.B = B;
						break;
					}

					case LuauOpcode.Length:
					{
						Instruction instruction = Emit(Opcode.Len);
						instruction.A = A;
						instruction.B = B;
						break;
					}

					case LuauOpcode.IDiv:
						EmitFloorDiv(A, B, null, C);
						break;

					case LuauOpcode.IDivK:
						EmitFloorDiv(A, B, constants[C], -1);
						break;

					case LuauOpcode.ForNPrep:
						EmitForNPrep(A, nextPc + SignExtend16(D), nextPc);
						break;

					case LuauOpcode.ForNLoop:
						EmitForNLoop(A, nextPc + SignExtend16(D), nextPc);
						break;

					case LuauOpcode.ForGPrep:
					case LuauOpcode.ForGPrepInext:
					case LuauOpcode.ForGPrepNext:
						EmitJump(nextPc + SignExtend16(D));
						break;

					case LuauOpcode.ForGLoop:
					{
						Instruction instruction = Emit(Opcode.TForLoop);
						instruction.A = A;
						instruction.C = AUX & 0xFF;
						EmitJump(pc + 1 + SignExtend16(D));
						break;
					}

					default:
						throw new NotSupportedException($"Luau opcode {op} is not supported by this front-end yet.");
				}

				if (code.Count > first)
					pcMap[pc] = code[first];

				pc = nextPc;
			}

			for (int i = 0; i < pcMap.Length; i++)
			{
				if (pcMap[i] != null)
					continue;

				Instruction next = null;
				for (int j = i + 1; j < pcMap.Length && next == null; j++)
					next = pcMap[j];

				if (next == null && code.Count > 0)
					next = code[code.Count - 1];

				pcMap[i] = next;
			}

			foreach (var patch in patches)
			{
				if (patch.Item2 < 0 || patch.Item2 >= pcMap.Length || pcMap[patch.Item2] == null)
					throw new InvalidOperationException($"Luau jump target {patch.Item2} is outside the function.");

				patch.Item1.RefOperands[0] = pcMap[patch.Item2];
			}

			chunk.UpdateMappings();
			foreach (Instruction instruction in chunk.Instructions)
				instruction.UpdateRegisters();
		}

		private static Opcode ToOpcode(LuauOpcode op)
		{
			switch (op)
			{
				case LuauOpcode.Add:
				case LuauOpcode.AddK:
					return Opcode.Add;
				case LuauOpcode.Sub:
				case LuauOpcode.SubK:
					return Opcode.Sub;
				case LuauOpcode.Mul:
				case LuauOpcode.MulK:
					return Opcode.Mul;
				case LuauOpcode.Div:
				case LuauOpcode.DivK:
					return Opcode.Div;
				case LuauOpcode.Mod:
				case LuauOpcode.ModK:
					return Opcode.Mod;
				case LuauOpcode.Pow:
				case LuauOpcode.PowK:
					return Opcode.Pow;
				default:
					throw new ArgumentOutOfRangeException(nameof(op));
			}
		}
	}
}
