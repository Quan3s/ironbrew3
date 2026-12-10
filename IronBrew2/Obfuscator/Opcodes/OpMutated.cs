using System.Text.RegularExpressions;
using IronBrew2.Bytecode_Library.IR;

namespace IronBrew2.Obfuscator.Opcodes
{
	/// <summary>
	/// A mutated copy of a real handler. The register roles A/B/C are stored in a
	/// random physical permutation: the handler source is rewritten to read the
	/// permuted slots and each instruction assigned to this mutation has its
	/// A/B/C fields (and constant mask bits) permuted the same way at
	/// serialization time.
	/// </summary>
	public class OpMutated : VOpcode
	{
		public int MutationId;
		public VOpcode Mutated;
		public int[] Registers;

		private static readonly string[] Tokens = {"OP_A", "OP_B", "OP_C"};

		private static readonly InstructionConstantMask[] Masks =
		{
			InstructionConstantMask.RA,
			InstructionConstantMask.RB,
			InstructionConstantMask.RC
		};

		public override bool IsInstruction(Instruction instruction) =>
			false;

		public override string GetObfuscated(ObfuscationContext context)
		{
			string code = Mutated.GetObfuscated(context);

			return Regex.Replace(code, @"\bOP_([ABC])\b", m =>
			{
				int logical = "ABC".IndexOf(m.Groups[1].Value[0]);
				return Tokens[Registers[logical]];
			});
		}

		public override void Mutate(Instruction instruction)
		{
			Mutated.Mutate(instruction);

			int[] values = {instruction.A, instruction.B, instruction.C};
			int[] permuted = new int[3];

			for (int logical = 0; logical < 3; logical++)
				permuted[Registers[logical]] = values[logical];

			instruction.A = permuted[0];
			instruction.B = permuted[1];
			instruction.C = permuted[2];

			InstructionConstantMask mask = instruction.ConstantMask;
			InstructionConstantMask permutedMask = 0;

			for (int logical = 0; logical < 3; logical++)
				if ((mask & Masks[logical]) != 0)
					permutedMask |= Masks[Registers[logical]];

			instruction.ConstantMask = permutedMask;
		}
	}
}
