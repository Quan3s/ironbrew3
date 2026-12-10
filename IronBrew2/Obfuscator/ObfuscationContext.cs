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
		/// Physical slot inside an instruction table for Enum, A, B and C.
		/// A random permutation of 1..4, shared by the generated handlers.
		/// The per-function encoding parameters live in ChunkLayout.
		/// </summary>
		public int[] SlotMapping;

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

			XorSeed = RandomSource.Next(256);
			XorMul = RandomSource.Next(1, 128) * 2 + 1;
			XorAdd = RandomSource.Next(256);
			XorKeyA = RandomKey();
			XorKeyB = RandomKey();
		}

		private static int[] RandomKey() =>
			Enumerable.Range(0, RandomSource.Next(16, 33))
			          .Select(_ => RandomSource.Next(256))
			          .ToArray();
	}
}
