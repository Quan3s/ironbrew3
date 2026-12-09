using System.Collections.Generic;
using IronBrew2.Bytecode_Library.Bytecode;
using IronBrew2.Bytecode_Library.IR;

namespace IronBrew2.Obfuscator.Control_Flow.Types
{
	/// <summary>
	/// Moves comparison operands into dedicated scratch registers before the
	/// test and clears them on both outgoing paths. This hides the original
	/// register/constant usage from the surrounding code and makes the test
	/// operands look like ordinary locals.
	///
	/// Only Eq/Lt/Le with A=0 and a forward jump target are rewritten; those are
	/// the patterns the VM semantics are well defined for.
	/// </summary>
	public static class TestPreserve
	{
		public static void DoInstructions(Chunk chunk, List<Instruction> instructions)
		{
			int nextScratch = chunk.StackSize;

			bool AllocateScratch(out int first, out int second)
			{
				first = second = 0;
				if (nextScratch + 2 > 250)
					return false;

				first = nextScratch + 1;
				second = nextScratch + 2;
				nextScratch += 2;
				chunk.StackSize = (byte) nextScratch;
				return true;
			}

			for (int idx = 0; idx < instructions.Count; idx++)
			{
				Instruction i = instructions[idx];

				if (i.OpCode != Opcode.Eq && i.OpCode != Opcode.Lt && i.OpCode != Opcode.Le)
					continue;

				if (i.A != 0)
					continue;

				int currentIndex = chunk.InstructionMap[i];
				if (currentIndex + 1 >= chunk.Instructions.Count)
					continue;

				Instruction following = chunk.Instructions[currentIndex + 1];
				if (following.OpCode != Opcode.Jmp || !(following.RefOperands[0] is Instruction jumpTarget))
					continue;

				if (!chunk.InstructionMap.TryGetValue(jumpTarget, out int jumpTargetIndex) ||
				    jumpTargetIndex <= currentIndex)
					continue;

				if (!AllocateScratch(out int mReg1, out int mReg2))
					return;

				Instruction ma, mb;

				if (i.RefOperands[0] is Constant c1)
				{
					ma = new Instruction(chunk, Opcode.LoadConst, c1);
					ma.A = mReg1;
				}
				else
				{
					ma = new Instruction(chunk, Opcode.Move);
					ma.A = mReg1;
					ma.B = i.B;
				}

				if (i.RefOperands[1] is Constant c2)
				{
					mb = new Instruction(chunk, Opcode.LoadConst, c2);
					mb.A = mReg2;
				}
				else
				{
					mb = new Instruction(chunk, Opcode.Move);
					mb.A = mReg2;
					mb.B = i.C;
				}

				Instruction loadbool1 = new Instruction(chunk, Opcode.LoadBool);
				loadbool1.A = mReg1;
				loadbool1.B = 0;

				Instruction loadbool2 = new Instruction(chunk, Opcode.LoadBool);
				loadbool2.A = mReg2;
				loadbool2.B = 0;

				i.B = mReg1;
				i.C = mReg2;

				i.SetupRefs();

				chunk.Instructions.InsertRange(chunk.InstructionMap[i] + 2,
					new[] {new Instruction(loadbool1), new Instruction(loadbool2)});
				chunk.Instructions.InsertRange(chunk.InstructionMap[i], new[] {ma, mb});
				chunk.UpdateMappings();

				chunk.Instructions.InsertRange(
					chunk.InstructionMap[(Instruction) chunk.Instructions[chunk.InstructionMap[i] + 1].RefOperands[0]],
					new[] {loadbool1, loadbool2});
				chunk.Instructions[chunk.InstructionMap[i] + 1].RefOperands[0] = loadbool1;
				chunk.UpdateMappings();

				foreach (Instruction ins in i.BackReferences)
					ins.RefOperands[0] = ma;
			}
		}
	}
}
