using System;
using System.Collections.Generic;

namespace IronBrew2.Luau
{
	public enum LuauOpcode
	{
		Nop, Break, LoadNil, LoadB, LoadN, LoadK, Move, GetGlobal, SetGlobal, GetUpval, SetUpval,
		CloseUpvals, GetImport, GetTable, SetTable, GetTableKs, SetTableKs, GetTableN, SetTableN,
		NewClosure, NameCall, Call, Return, Jump, JumpBack, JumpIf, JumpIfNot, JumpIfEq, JumpIfLe,
		JumpIfLt, JumpIfNotEq, JumpIfNotLe, JumpIfNotLt, Add, Sub, Mul, Div, Mod, Pow, AddK, SubK,
		MulK, DivK, ModK, PowK, And, Or, AndK, OrK, Concat, Not, Minus, Length, NewTable, DupTable,
		SetList, ForNPrep, ForNLoop, ForGLoop, ForGPrepInext, FastCall3, ForGPrepNext, NativeCall,
		GetVarArgs, DupClosure, PrepVarArgs, LoadKx, JumpX, FastCall, Coverage, Capture, SubRk,
		DivRk, FastCall1, FastCall2, FastCall2K, ForGPrep, JumpXEqKNil, JumpXEqKB, JumpXEqKN,
		JumpXEqKS, IDiv, IDivK, GetUdataKs, SetUdataKs, NameCallUdata, NewClassMember, CallFB,
		CmpProto, FastPCall, NewClass, Construct, FinConstruct, GetPrivateField, SetPrivateField
	}

	public enum LuauConstantTag
	{
		Nil = 0,
		Boolean = 1,
		Number = 2,
		String = 3,
		Import = 4,
		Table = 5,
		Closure = 6,
		Vector = 7,
		TableWithConstants = 8,
		IntegerDeprecated = 9,
		ClassShape = 10,
		VectorD = 11
	}

	public class LuauConstant
	{
		public LuauConstantTag Tag;
		public bool Boolean;
		public double Number;
		public string String;
		public uint ImportId;
		public List<int> TableKeys = new List<int>();
		public List<Tuple<int, int>> TablePairs = new List<Tuple<int, int>>();
		public int ClosureId;
		public double[] Vector;

		public override string ToString()
		{
			switch (Tag)
			{
				case LuauConstantTag.Boolean: return "bool:" + Boolean;
				case LuauConstantTag.Number: return "num:" + Number;
				case LuauConstantTag.String: return "str:" + String;
				case LuauConstantTag.Import: return "import:" + ImportId;
				case LuauConstantTag.Closure: return "closure:" + ClosureId;
				default: return Tag.ToString();
			}
		}
	}

	public class LuauProto
	{
		public int Id;
		public int MaxStackSize;
		public int NumParams;
		public int NumUpvalues;
		public bool IsVararg;
		public byte Flags;
		public string DebugName = "";
		public int LineDefined;
		public List<uint> Code = new List<uint>();
		public List<LuauConstant> Constants = new List<LuauConstant>();
		public List<int> ChildProtos = new List<int>();
	}

	public class LuauBytecodeFile
	{
		public byte Version;
		public byte TypesVersion;
		public List<string> Strings = new List<string>();
		public List<LuauProto> Protos = new List<LuauProto>();
		public int MainProtoId;
	}

	internal class LuauReader
	{
		private readonly byte[] _data;
		public int Position;

		public LuauReader(byte[] data)
		{
			_data = data;
		}

		public int Length => _data.Length;

		public byte ReadByte()
		{
			if (Position >= _data.Length)
				throw new InvalidOperationException("Unexpected end of Luau bytecode.");

			return _data[Position++];
		}

		public uint ReadUInt32()
		{
			uint value = BitConverter.ToUInt32(_data, Position);
			Position += 4;
			return value;
		}

		public int ReadInt32()
		{
			int value = BitConverter.ToInt32(_data, Position);
			Position += 4;
			return value;
		}

		public ulong ReadUInt64()
		{
			ulong value = BitConverter.ToUInt64(_data, Position);
			Position += 8;
			return value;
		}

		public double ReadDouble()
		{
			double value = BitConverter.ToDouble(_data, Position);
			Position += 8;
			return value;
		}

		public float ReadSingle()
		{
			float value = BitConverter.ToSingle(_data, Position);
			Position += 4;
			return value;
		}

		public int ReadVarInt()
		{
			int result = 0;
			int shift = 0;

			while (true)
			{
				byte b = ReadByte();
				result |= (b & 0x7F) << shift;
				if ((b & 0x80) == 0)
					return result;

				shift += 7;
			}
		}

		public ulong ReadVarInt64()
		{
			ulong result = 0;
			int shift = 0;

			while (true)
			{
				byte b = ReadByte();
				result |= (ulong) (b & 0x7F) << shift;
				if ((b & 0x80) == 0)
					return result;

				shift += 7;
			}
		}

		public string ReadString(List<string> strings)
		{
			int index = ReadVarInt();
			if (index == 0)
				return null;

			return strings[index - 1];
		}

		public byte[] ReadRaw(int count)
		{
			byte[] result = new byte[count];
			Array.Copy(_data, Position, result, 0, count);
			Position += count;
			return result;
		}
	}
}
