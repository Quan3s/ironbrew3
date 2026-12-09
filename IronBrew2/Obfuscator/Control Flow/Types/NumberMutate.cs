using System;
using System.Collections.Generic;
using System.Linq;
using IronBrew2.Bytecode_Library.Bytecode;
using IronBrew2.Bytecode_Library.IR;
using IronBrew2.Extensions;

namespace IronBrew2.Obfuscator.Control_Flow.Types
{
	/// <summary>
	/// Splits numeric constants into an equivalent load + arithmetic pair, so a
	/// dumped constant table no longer contains the original literal.
	/// </summary>
	public static class NumberMutate
	{
		private static bool IsTest(Opcode opcode) =>
			opcode == Opcode.Eq || opcode == Opcode.Lt || opcode == Opcode.Le ||
			opcode == Opcode.Test || opcode == Opcode.TestSet;

		private static Constant GetOrAdd(Chunk chunk, double value)
		{
			Constant existing = chunk.Constants.FirstOrDefault(c => c.Type == ConstantType.Number &&
			                                                       (double) c.Data == value);
			if (existing != null)
				return existing;

			Constant constant = new Constant {Type = ConstantType.Number, Data = value};
			chunk.Constants.Add(constant);
			chunk.ConstantMap.Add(constant, chunk.Constants.Count - 1);
			return constant;
		}

		public static void DoInstructions(Chunk chunk, int maxMutations)
		{
			chunk.UpdateMappings();
			int budget = maxMutations > 0 ? maxMutations : Math.Max(1, chunk.Instructions.Count / 20);

			foreach (Instruction instr in chunk.Instructions.ToList())
			{
				if (budget <= 0)
					break;

				if (instr.OpCode != Opcode.LoadConst || instr.InstructionType == InstructionType.Data)
					continue;

				if (!(instr.RefOperands[0] is Constant constant) || constant.Type != ConstantType.Number)
					continue;

				double value = (double) constant.Data;
				if (double.IsNaN(value) || double.IsInfinity(value))
					continue;

				int idx = chunk.InstructionMap[instr];

				// Never split a load that feeds a test/jump pair or SetList data.
				if (idx > 0 && IsTest(chunk.Instructions[idx - 1].OpCode))
					continue;

				if (idx + 1 < chunk.Instructions.Count &&
				    chunk.Instructions[idx + 1].InstructionType == InstructionType.Data)
					continue;

				double delta = RandomSource.Next(-1000, 1001);
				if (delta == 0)
					delta = 1;

				bool useAdd = RandomSource.Next(2) == 0;
				Constant first = GetOrAdd(chunk, useAdd ? value - delta : value + delta);
				Constant second = GetOrAdd(chunk, delta);

				instr.RefOperands[0] = first;

				Instruction arithmetic = useAdd
					                         ? new Instruction(chunk, Opcode.Add)
					                         : new Instruction(chunk, Opcode.Sub);

				arithmetic.A = instr.A;
				arithmetic.B = instr.A;
				arithmetic.C = 256; // selects the constant-aware C variant before UpdateRegisters runs
				arithmetic.RefOperands[1] = second;

				chunk.Instructions.Insert(idx + 1, arithmetic);
				chunk.UpdateMappings();
				budget--;
			}

			foreach (Chunk sub in chunk.Functions)
				DoInstructions(sub, maxMutations);
		}
	}
}
