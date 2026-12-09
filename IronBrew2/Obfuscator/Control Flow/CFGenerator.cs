using System;
using System.Collections.Generic;
using System.Linq;
using IronBrew2.Bytecode_Library.Bytecode;
using IronBrew2.Bytecode_Library.IR;
using IronBrew2.Extensions;

namespace IronBrew2.Obfuscator.Control_Flow
{
	public class CFGenerator
	{
		public Instruction NextJMP(Chunk lc, Instruction Reference) =>
			new Instruction(lc, Opcode.Jmp, Reference);

		/// <summary>
		/// Builds a transparent junk block that ends by jumping to <paramref name="target"/>.
		/// The block only touches scratch registers above the chunk's stack size, so it
		/// cannot disturb live values, and it performs plausible loads/arithmetic instead
		/// of a bare random jump. Returns the entry jump that the caller appends.
		/// </summary>
		public Instruction BelievableRandom(Chunk lc, Instruction target)
		{
			List<Instruction> block = CreateBelievableBlock(lc, target);
			if (block.Count == 0)
				return NextJMP(lc, target);

			lc.Instructions.AddRange(block);
			lc.UpdateMappings();

			return NextJMP(lc, block[0]);
		}

		/// <summary>
		/// Inserts a transparent junk block directly after a terminating
		/// instruction. The block can never be reached by fallthrough and ends by
		/// jumping back to the original continuation, so it is semantically inert
		/// even if some unrelated jump targets the following instruction.
		/// </summary>
		public void InsertDeadBlock(Chunk lc, Instruction anchor)
		{
			int index = lc.InstructionMap[anchor] + 1;
			if (index >= lc.Instructions.Count)
				return;

			Instruction continuation = lc.Instructions[index];
			List<Instruction> block = CreateBelievableBlock(lc, continuation);
			if (block.Count == 0)
				return;

			lc.Instructions.InsertRange(index, block);
			lc.UpdateMappings();
		}

		private List<Instruction> CreateBelievableBlock(Chunk lc, Instruction target)
		{
			List<Instruction> block = new List<Instruction>();

			int baseReg = lc.StackSize + 1;
			if (baseReg + 3 > 250)
				return block;

			Constant c1 = GetOrAddConstant(lc, ConstantType.Number, (double) RandomSource.Next(1, 1000), out _);
			Constant c2 = GetOrAddConstant(lc, ConstantType.Number, (double) RandomSource.Next(1, 1000), out _);

			int r1 = baseReg;
			int r2 = baseReg + 1;
			int r3 = baseReg + 2;

			block.Add(new Instruction(lc, Opcode.LoadConst, c1) {A = r1});
			block.Add(new Instruction(lc, Opcode.LoadConst, c2) {A = r2});
			block.Add(new Instruction(lc, Opcode.Move) {A = r3, B = r1});

			switch (RandomSource.Next(3))
			{
				case 0:
					block.Add(new Instruction(lc, Opcode.Add) {A = r3, B = r3, C = r2});
					break;
				case 1:
					block.Add(new Instruction(lc, Opcode.Sub) {A = r3, B = r3, C = r2});
					break;
				default:
					block.Add(new Instruction(lc, Opcode.Mul) {A = r3, B = r3, C = r2});
					break;
			}

			block.Add(new Instruction(lc, Opcode.Test) {A = r3, C = 0});
			block.Add(new Instruction(lc, Opcode.Jmp, target));

			return block;
		}
		
		public Constant GetOrAddConstant(Chunk chunk, ConstantType type, dynamic constant, out int constantIndex)
		{
			var current =
				chunk.Constants.FirstOrDefault(c => c.Type == type &&
				                                    c.Data == constant); // type checking to prevent errors i guess
			if (current != null)
			{
				constantIndex = chunk.Constants.IndexOf(current);
				return current;
			}

			Constant newConst = new Constant
			                    {
				                    Type = type,
				                    Data = constant
			                    };


			constantIndex = chunk.Constants.Count;

			chunk.Constants.Add(newConst);
			chunk.ConstantMap.Add(newConst, constantIndex);

			return newConst;
		}
	}
}
