using System;
using System.Collections.Generic;
using System.Linq;
using IronBrew2.Extensions;

namespace IronBrew2.Obfuscator
{
	/// <summary>
	/// Per-function encoding parameters. Every serialized chunk carries its own
	/// layout in a small header, so a dumper cannot assume one global format for
	/// the whole VM.
	/// </summary>
	public class ChunkLayout
	{
		public int[] ConstantMapping; // 16-bit tag per ConstantType
		public int EnumMultiplier;
		public int EnumInverse;
		public int EnumOffset;

		public int DescriptorDataStart, DescriptorDataEnd;
		public int DescriptorTypeStart, DescriptorTypeEnd;
		public int DescriptorMaskStart, DescriptorMaskEnd;

		public int[] InstructionTypeMapping;
		public int AsBxBias;

		public static ChunkLayout Create(RandomStream random)
		{
			ChunkLayout layout = new ChunkLayout();

			layout.ConstantMapping = new int[4];
			HashSet<int> tags = new HashSet<int>();
			for (int i = 0; i < layout.ConstantMapping.Length; i++)
			{
				int tag;
				do
				{
					tag = random.Next(1, 65536);
				} while (!tags.Add(tag));

				layout.ConstantMapping[i] = tag;
			}

			do
			{
				layout.EnumMultiplier = random.Next(1, 32768) * 2 + 1;
			} while (layout.EnumMultiplier == 1 || layout.EnumMultiplier == 65535);

			layout.EnumInverse = ModInverse(layout.EnumMultiplier, 65536);
			layout.EnumOffset = random.Next(65536);

			layout.InstructionTypeMapping = new[] {0, 1, 2, 3};
			random.Shuffle(layout.InstructionTypeMapping);

			AssignDescriptorLayout(layout, random);

			layout.AsBxBias = random.Next(0x20000, 0x40000);

			return layout;
		}

		public int PackInstructionTypeMapping()
		{
			int packed = 0;
			for (int i = 0; i < 4; i++)
				packed |= InstructionTypeMapping[i] << (i * 2);

			return packed;
		}

		private static void AssignDescriptorLayout(ChunkLayout layout, RandomStream random)
		{
			var fields = new List<Tuple<string, int>>
			{
				Tuple.Create("data", 1),
				Tuple.Create("type", 2),
				Tuple.Create("mask", 3)
			};

			random.Shuffle(fields);

			int position = 1;
			for (int i = 0; i < fields.Count; i++)
			{
				int size = fields[i].Item2;
				int remaining = fields.Skip(i + 1).Sum(f => f.Item2);
				int maxSlack = 8 - (position - 1) - size - remaining;
				int slack = maxSlack > 0 ? random.Next(maxSlack + 1) : 0;

				position += slack;
				int start = position;
				int end = position + size - 1;

				switch (fields[i].Item1)
				{
					case "data":
						layout.DescriptorDataStart = start;
						layout.DescriptorDataEnd = end;
						break;
					case "type":
						layout.DescriptorTypeStart = start;
						layout.DescriptorTypeEnd = end;
						break;
					default:
						layout.DescriptorMaskStart = start;
						layout.DescriptorMaskEnd = end;
						break;
				}

				position = end + 1;
			}
		}

		private static int ModInverse(int value, int modulus)
		{
			int oldR = modulus, r = value;
			int oldT = 0, t = 1;

			while (r != 0)
			{
				int q = oldR / r;

				int tmpR = oldR - q * r;
				oldR = r;
				r = tmpR;

				int tmpT = oldT - q * t;
				oldT = t;
				t = tmpT;
			}

			if (oldR != 1)
				throw new InvalidOperationException("Value has no modular inverse.");

			return (oldT % modulus + modulus) % modulus;
		}
	}
}
