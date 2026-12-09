using System;
using System.Collections.Generic;
using System.Text;

namespace IronBrew2.Luau
{
	/// <summary>
	/// Reads Luau bytecode (LBC format) into a version-independent model.
	/// Tested against bytecode version 14, type version 3.
	/// </summary>
	public static class LuauDeserializer
	{
		public const int MinVersion = 3;
		public const int MaxVersion = 14;

		public static LuauBytecodeFile Deserialize(byte[] data)
		{
			LuauReader reader = new LuauReader(data);
			LuauBytecodeFile file = new LuauBytecodeFile();

			byte version = reader.ReadByte();
			if (version == 0)
			{
				string message = Encoding.UTF8.GetString(data, 1, data.Length - 1);
				throw new InvalidOperationException("Luau compiler error: " + message);
			}

			if (version < MinVersion || version > MaxVersion)
				throw new InvalidOperationException($"Unsupported Luau bytecode version {version} (expected {MinVersion}..{MaxVersion}).");

			file.Version = version;

			byte typesVersion = 0;
			if (version >= 4)
			{
				typesVersion = reader.ReadByte();
				file.TypesVersion = typesVersion;
			}

			int stringCount = reader.ReadVarInt();
			for (int i = 0; i < stringCount; i++)
			{
				int length = reader.ReadVarInt();
				byte[] bytes = reader.ReadRaw(length);
				file.Strings.Add(Encoding.Latin1.GetString(bytes));
			}

			if (version >= 4 && typesVersion == 3)
			{
				byte index = reader.ReadByte();
				while (index != 0)
				{
					reader.ReadString(file.Strings); // userdata type name
					index = reader.ReadByte();
				}
			}

			int protoCount = reader.ReadVarInt();
			for (int i = 0; i < protoCount; i++)
				file.Protos.Add(new LuauProto {Id = i});

			for (int i = 0; i < protoCount; i++)
			{
				int protoSize = 0;
				int protoStart = reader.Position;

				if (version >= 12)
					protoSize = reader.ReadVarInt();

				protoStart = reader.Position;
				ReadProto(reader, file, file.Protos[i], version, typesVersion);

				if (version >= 12)
					reader.Position = protoStart + protoSize;
			}

			file.MainProtoId = reader.ReadVarInt();
			return file;
		}

		private static void ReadProto(LuauReader reader, LuauBytecodeFile file, LuauProto proto, byte version, byte typesVersion)
		{
			proto.MaxStackSize = reader.ReadByte();
			proto.NumParams = reader.ReadByte();
			proto.NumUpvalues = reader.ReadByte();
			proto.IsVararg = reader.ReadByte() != 0;

			if (version >= 4)
			{
				proto.Flags = reader.ReadByte();

				int typeSize = reader.ReadVarInt();
				reader.Position += typeSize;
			}

			int codeSize = reader.ReadVarInt();
			for (int i = 0; i < codeSize; i++)
				proto.Code.Add(reader.ReadUInt32());

			int constantCount = reader.ReadVarInt();
			for (int i = 0; i < constantCount; i++)
				proto.Constants.Add(ReadConstant(reader, file));

			int childCount = reader.ReadVarInt();
			for (int i = 0; i < childCount; i++)
				proto.ChildProtos.Add(reader.ReadVarInt());

			proto.LineDefined = reader.ReadVarInt();
			proto.DebugName = reader.ReadString(file.Strings) ?? "";

			byte lineInfo = reader.ReadByte();
			if (lineInfo != 0)
			{
				byte lineGapLog2 = reader.ReadByte();
				int intervals = ((codeSize - 1) >> lineGapLog2) + 1;
				reader.Position += codeSize; // line deltas (bytes)
				reader.Position += intervals * 4; // absolute lines (int32)
			}

			byte debugInfo = reader.ReadByte();
			if (debugInfo != 0)
			{
				int localCount = reader.ReadVarInt();
				for (int i = 0; i < localCount; i++)
				{
					reader.ReadString(file.Strings);
					reader.ReadVarInt();
					reader.ReadVarInt();
					reader.ReadByte();
				}

				int upvalueCount = reader.ReadVarInt();
				for (int i = 0; i < upvalueCount; i++)
					reader.ReadString(file.Strings);
			}

			if (version >= 11)
			{
				int feedbackSize = reader.ReadVarInt();
				for (int i = 0; i < feedbackSize; i++)
				{
					byte slotType = reader.ReadByte();
					switch (slotType)
					{
						case 0: // LFT_CALLTARGET
						case 1: // LFT_CONSTRUCT
							reader.ReadVarInt();
							break;
						default:
							throw new InvalidOperationException("Unknown Luau feedback slot type " + slotType);
					}
				}
			}

			if (version >= 12 && (proto.Flags & (1 << 3)) != 0) // LPF_INLINABLE
				reader.ReadVarInt64();
		}

		private static LuauConstant ReadConstant(LuauReader reader, LuauBytecodeFile file)
		{
			LuauConstant constant = new LuauConstant
			{
				Tag = (LuauConstantTag) reader.ReadByte()
			};

			switch (constant.Tag)
			{
				case LuauConstantTag.Nil:
					break;
				case LuauConstantTag.Boolean:
					constant.Boolean = reader.ReadByte() != 0;
					break;
				case LuauConstantTag.Number:
					constant.Number = reader.ReadDouble();
					break;
				case LuauConstantTag.String:
					constant.String = reader.ReadString(file.Strings);
					break;
				case LuauConstantTag.Import:
					constant.ImportId = reader.ReadUInt32();
					break;
				case LuauConstantTag.Table:
				{
					int keys = reader.ReadVarInt();
					for (int i = 0; i < keys; i++)
						constant.TableKeys.Add(reader.ReadVarInt());
					break;
				}
				case LuauConstantTag.Closure:
					constant.ClosureId = reader.ReadVarInt();
					break;
				case LuauConstantTag.Vector:
					constant.Vector = new[]
					{
						(double) reader.ReadSingle(), (double) reader.ReadSingle(),
						(double) reader.ReadSingle(), (double) reader.ReadSingle()
					};
					break;
				case LuauConstantTag.TableWithConstants:
				{
					int keys = reader.ReadVarInt();
					for (int i = 0; i < keys; i++)
					{
						int key = reader.ReadVarInt();
						int value = reader.ReadInt32();
						constant.TablePairs.Add(Tuple.Create(key, value));
					}
					break;
				}
				case LuauConstantTag.VectorD:
					constant.Vector = new[]
					{
						reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble()
					};
					break;
				default:
					throw new InvalidOperationException("Unsupported Luau constant tag " + constant.Tag);
			}

			return constant;
		}
	}
}
