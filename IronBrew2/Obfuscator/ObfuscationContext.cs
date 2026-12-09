using System;
using System.Collections.Generic;
using System.Linq;
using IronBrew2.Bytecode_Library.Bytecode;
using IronBrew2.Bytecode_Library.IR;
using IronBrew2.Extensions;

namespace IronBrew2.Obfuscator
{
	public enum ChunkStep
	{
		ParameterCount,
		StringTable,
		Instructions,
		Functions,
		LineInfo,
		StepCount
	}
	
	public class ObfuscationContext
	{
		public Chunk HeadChunk;
		public ChunkStep[] ChunkSteps;

		/// <summary>
		/// Random 16-bit tag assigned to each ConstantType. No two types share a
		/// tag, and the tag space is the full 16-bit range instead of a 4-element
		/// permutation.
		/// </summary>
		public int[] ConstantMapping;

		/// <summary>
		/// Physical slot inside an instruction table for Enum, A, B and C.
		/// A random permutation of 1..4, so the instruction layout changes on
		/// every build.
		/// </summary>
		public int[] SlotMapping;

		/// <summary>
		/// Virtual opcodes are stored as (VIndex * EnumMultiplier + EnumOffset)
		/// mod 65536 and decoded with EnumInverse at runtime.
		/// </summary>
		public int EnumMultiplier;
		public int EnumInverse;
		public int EnumOffset;

		/// <summary>
		/// Bit layout of the per-instruction descriptor byte: one bit for the
		/// data flag, two bits for the instruction type, three bits for the
		/// constant mask. Randomly arranged within the byte on every build.
		/// </summary>
		public int DescriptorDataStart, DescriptorDataEnd;
		public int DescriptorTypeStart, DescriptorTypeEnd;
		public int DescriptorMaskStart, DescriptorMaskEnd;

		/// <summary>Random numeric code assigned to each InstructionType.</summary>
		public int[] InstructionTypeMapping;

		/// <summary>Bias added to Bx/AsBx operands before serialization.</summary>
		public int AsBxBias;

		/// <summary>
		/// Key material for the bytecode keystream. XorKeyA/XorKeyB are combined
		/// with a rolling state seeded by XorSeed; XorMul/XorAdd vary the
		/// position term.
		/// </summary>
		public int XorSeed;
		public int XorMul;
		public int XorAdd;
		public int[] XorKeyA;
		public int[] XorKeyB;

		public Dictionary<Opcode, VOpcode> InstructionMapping = new Dictionary<Opcode, VOpcode>();
		
		public ObfuscationContext(Chunk chunk)
		{
			HeadChunk = chunk;
			ChunkSteps = Enumerable.Range(0, (int) ChunkStep.StepCount).Select(i => (ChunkStep) i).ToArray();
			ChunkSteps.Shuffle();

			SlotMapping = new[] {1, 2, 3, 4};
			SlotMapping.Shuffle();

			ConstantMapping = new int[4];
			HashSet<int> usedTags = new HashSet<int>();
			for (int i = 0; i < ConstantMapping.Length; i++)
			{
				int tag;
				do
				{
					tag = RandomSource.Next(1, 65536);
				} while (!usedTags.Add(tag));

				ConstantMapping[i] = tag;
			}

			do
			{
				EnumMultiplier = RandomSource.Next(1, 32768) * 2 + 1;
			} while (EnumMultiplier == 1 || EnumMultiplier == 65535);

			EnumInverse = ModInverse(EnumMultiplier, 65536);
			EnumOffset = RandomSource.Next(65536);

			InstructionTypeMapping = new[] {0, 1, 2, 3};
			InstructionTypeMapping.Shuffle();

			AssignDescriptorLayout();

			AsBxBias = RandomSource.Next(0x20000, 0x40000);

			XorSeed = RandomSource.Next(256);
			XorMul = RandomSource.Next(1, 128) * 2 + 1;
			XorAdd = RandomSource.Next(256);
			XorKeyA = RandomKey();
			XorKeyB = RandomKey();
		}

		private void AssignDescriptorLayout()
		{
			var fields = new List<Tuple<string, int>>
			{
				Tuple.Create("data", 1),
				Tuple.Create("type", 2),
				Tuple.Create("mask", 3)
			};

			fields.Shuffle();

			int position = 1;
			for (int i = 0; i < fields.Count; i++)
			{
				int size = fields[i].Item2;
				int remaining = fields.Skip(i + 1).Sum(f => f.Item2);
				int maxSlack = 8 - (position - 1) - size - remaining;
				int slack = maxSlack > 0 ? RandomSource.Next(maxSlack + 1) : 0;

				position += slack;
				int start = position;
				int end = position + size - 1;

				switch (fields[i].Item1)
				{
					case "data":
						DescriptorDataStart = start;
						DescriptorDataEnd = end;
						break;
					case "type":
						DescriptorTypeStart = start;
						DescriptorTypeEnd = end;
						break;
					default:
						DescriptorMaskStart = start;
						DescriptorMaskEnd = end;
						break;
				}

				position = end + 1;
			}
		}

		private static int[] RandomKey() =>
			Enumerable.Range(0, RandomSource.Next(16, 33))
			          .Select(_ => RandomSource.Next(256))
			          .ToArray();

		public static int ModInverse(int value, int modulus)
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
