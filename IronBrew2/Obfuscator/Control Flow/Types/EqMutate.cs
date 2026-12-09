using System.Collections.Generic;
using System.Linq;
using IronBrew2.Bytecode_Library.Bytecode;
using IronBrew2.Bytecode_Library.IR;

namespace IronBrew2.Obfuscator.Control_Flow.Types
{
	/// <summary>
	/// Rewrites `Eq + Jmp` into an equivalent pair of Lt/Le tests:
	///
	///   Lt a b
	///   Jmp continue        (false path of Lt)
	///   Jmp target          (true path of Lt: a &lt; b, so Eq is false)
	/// continue:
	///   Le a b
	///   Jmp target          (false path: a &gt; b, so Eq is false)
	///   ...                 (fallthrough: a == b, Eq was true)
	/// </summary>
	public static class EQMutate
	{
		public static void DoInstructions(Chunk chunk, List<Instruction> instructions)
		{
			chunk.UpdateMappings();

			foreach (Instruction eq in instructions.ToList())
			{
				if (eq.OpCode != Opcode.Eq)
					continue;

				if (!chunk.InstructionMap.TryGetValue(eq, out int index))
					continue;

				if (index + 2 >= chunk.Instructions.Count)
					continue;

				Instruction jump = chunk.Instructions[index + 1];
				if (jump.OpCode != Opcode.Jmp || !(jump.RefOperands[0] is Instruction target))
					continue;

				// Only rewrite the straight-line conditional pattern we can
				// reason about: A=0 and a forward target.
				if (eq.A != 0 || !chunk.InstructionMap.TryGetValue(target, out int targetIndex) || targetIndex <= index)
					continue;

				Instruction less = new Instruction(eq) {OpCode = Opcode.Lt};
				Instruction lessEqual = new Instruction(eq) {OpCode = Opcode.Le};

				Instruction jumpContinue = new Instruction(chunk, Opcode.Jmp, lessEqual);
				Instruction jumpTarget1 = new Instruction(chunk, Opcode.Jmp, target);
				Instruction jumpTarget2 = new Instruction(chunk, Opcode.Jmp, target);

				chunk.Instructions.InsertRange(index,
					new[] {less, jumpContinue, jumpTarget1, lessEqual, jumpTarget2});

				chunk.Instructions.Remove(eq);
				chunk.Instructions.Remove(jump);
				chunk.UpdateMappings();

				foreach (Instruction backReference in eq.BackReferences)
					if (backReference.RefOperands[0] == eq)
						backReference.RefOperands[0] = less;

				foreach (Instruction backReference in jump.BackReferences)
					if (backReference.RefOperands[0] == jump)
						backReference.RefOperands[0] = target;

				// Back-reference lists are not always complete; rewrite every
				// operand that still points at the removed instructions.
				foreach (Instruction instruction in chunk.Instructions)
				{
					for (int i = 0; i < instruction.RefOperands.Length; i++)
					{
						if (instruction.RefOperands[i] == eq)
							instruction.RefOperands[i] = less;
						else if (instruction.RefOperands[i] == jump)
							instruction.RefOperands[i] = target;
					}
				}

				chunk.UpdateMappings();
				foreach (Instruction instruction in chunk.Instructions)
					instruction.UpdateRegisters();
			}
		}
	}
}
