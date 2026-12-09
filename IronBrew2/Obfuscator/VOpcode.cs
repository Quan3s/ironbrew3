using IronBrew2.Bytecode_Library.IR;

namespace IronBrew2.Obfuscator
{
	public abstract class VOpcode
	{
		public int VIndex;
		
		public abstract bool IsInstruction(Instruction instruction);
		public abstract string GetObfuscated(ObfuscationContext context);
		public virtual void Mutate(Instruction instruction) { }

		/// <summary>
		/// Recomputes the offset encoded in the instruction following a test and
		/// stores the absolute target in this instruction. The next instruction
		/// must be refreshed first: freshly inserted jumps still hold a stale
		/// relative offset until they are serialized.
		/// </summary>
		protected static void UpdateNextInstruction(Instruction instruction)
		{
			Instruction next = instruction.Chunk.Instructions[instruction.PC + 1];
			next.UpdateRegisters();

			instruction.B = instruction.PC + next.B + 2;
			instruction.InstructionType = InstructionType.AsBxC;
		}
	}
}