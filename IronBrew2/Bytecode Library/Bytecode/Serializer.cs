using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using IronBrew2.Bytecode_Library.IR;
using IronBrew2.Obfuscator;
using IronBrew2.Extensions;
using IronBrew2.Obfuscator.Encryption;

namespace IronBrew2.Bytecode_Library.Bytecode
{
	public class Serializer
	{
		private ObfuscationContext _context;
		private ObfuscationSettings _settings;
		private Encoding _latin1 = Encoding.Latin1;
		private XorKeystream _keystream;
		private int _functionCounter;

		public Serializer(ObfuscationContext context, ObfuscationSettings settings)
		{
			_context = context;
			_settings = settings;
		}

		public byte[] SerializeLChunk(Chunk chunk)
		{
			_keystream = new XorKeystream(_context.XorSeed, _context.XorKeyA, _context.XorKeyB,
				_context.XorMul, _context.XorAdd);
			_functionCounter = 0;
			return SerializeLChunk(chunk, true);
		}

		private byte[] SerializeLChunk(Chunk chunk, bool factorXor)
		{
			List<byte> bytes = new List<byte>();
			ChunkLayout layout = ChunkLayout.Create(RandomSource.Fork("func:" + _functionCounter++));

			void WriteByte(byte b)
			{
				if (factorXor)
					b ^= _keystream.Next();
				
				bytes.Add(b);
			}

			void Write(byte[] b, bool checkEndian = true)
			{
				if (!BitConverter.IsLittleEndian && checkEndian)
					b = Enumerable.Reverse(b).ToArray();

				foreach (byte raw in b)
				{
					byte value = raw;
					if (factorXor)
						value ^= _keystream.Next();

					bytes.Add(value);
				}
			}
			
			void WriteInt32(int i) =>
				Write(BitConverter.GetBytes(i));
			
			void WriteInt16(short i) =>
				Write(BitConverter.GetBytes(i));
			
			void WriteNumber(double d) =>
				Write(BitConverter.GetBytes(d));
			
			void WriteString(string s)
			{
				byte[] sBytes = _latin1.GetBytes(s);
				
				WriteInt32(sBytes.Length);
				Write(sBytes, false);
			}
						
			void WriteBool(bool b) =>
				Write(BitConverter.GetBytes(b));

			void SerializeInstruction(Instruction inst)
			{
				if (inst.InstructionType == InstructionType.Data)
				{
					WriteByte((byte) (1 << (layout.DescriptorDataStart - 1)));
					return;
				}
				inst.UpdateRegisters();

				var cData = inst.CustomData;
				int opCode = (int)inst.OpCode;
				
				if (cData != null)
				{
					var virtualOpcode = cData.Opcode;
					
					opCode = cData.WrittenOpcode?.VIndex ?? virtualOpcode.VIndex;
					virtualOpcode?.Mutate(inst);
				}

				int t = layout.InstructionTypeMapping[(int)inst.InstructionType];
				int m = (int)inst.ConstantMask;

				int descriptor = (t << (layout.DescriptorTypeStart - 1)) |
				                 (m << (layout.DescriptorMaskStart - 1));

				WriteByte((byte) descriptor);
				WriteInt16((short)((opCode * layout.EnumMultiplier + layout.EnumOffset) & 0xFFFF));
				WriteInt16((short)inst.A);
				
				int b = inst.B;
				int c = inst.C;

				switch (inst.InstructionType)
				{
					case InstructionType.AsBx:
						b += layout.AsBxBias;
						WriteInt32(b);
						break;
					case InstructionType.AsBxC:
						b += layout.AsBxBias;
						WriteInt32(b);
						WriteInt16((short)c);
						break;
					case InstructionType.ABC:
						WriteInt16((short)b);
						WriteInt16((short)c);
						break;
					case InstructionType.ABx:
						WriteInt32(b);
						break;
				}
				
			}

			// Per-function layout header, read by the VM before the chunk body.
			WriteInt16((short) layout.EnumMultiplier);
			WriteInt16((short) layout.EnumInverse);
			WriteInt16((short) layout.EnumOffset);
			foreach (int tag in layout.ConstantMapping)
				WriteInt16((short) tag);
			WriteByte((byte) layout.DescriptorDataStart);
			WriteByte((byte) layout.DescriptorTypeStart);
			WriteByte((byte) layout.DescriptorMaskStart);
			WriteByte((byte) layout.PackInstructionTypeMapping());
			WriteInt32(layout.AsBxBias);
			
			chunk.UpdateMappings();
			
			WriteInt32(chunk.Constants.Count);
			foreach (Constant c in chunk.Constants)
			{
				WriteInt16((short)layout.ConstantMapping[(int)c.Type]);
				switch (c.Type)
				{
					case ConstantType.Boolean:
						WriteBool(c.Data);
						break;
					case ConstantType.Number:
						WriteNumber(c.Data);	
						break;
					case ConstantType.String:
						WriteString(c.Data);
						break;
				}
			}
			
			for (int i = 0; i < (int) ChunkStep.StepCount; i++)
			{
				switch (_context.ChunkSteps[i])
				{
					case ChunkStep.ParameterCount:
						WriteByte(chunk.ParameterCount);
						break;
					case ChunkStep.Instructions:
						WriteInt32(chunk.Instructions.Count);
						
						foreach (Instruction ins in chunk.Instructions)
							SerializeInstruction(ins);
						break;
					case ChunkStep.Functions:
						WriteInt32(chunk.Functions.Count);
						foreach (Chunk c in chunk.Functions)
							Write(SerializeLChunk(c, false));
						
						break;
					case ChunkStep.LineInfo when _settings.PreserveLineInfo:
						WriteInt32(chunk.Instructions.Count);
						foreach (var instr in chunk.Instructions)
							WriteInt32(instr.Line);	
						break;
				}
			}
			
			return bytes.ToArray();
		}
	}
}
