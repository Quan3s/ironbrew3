using System;
using System.Collections.Generic;
using System.Linq;
using IronBrew2.Bytecode_Library.Bytecode;
using IronBrew2.Bytecode_Library.IR;
using IronBrew2.Extensions;
using IronBrew2.Obfuscator.Control_Flow.Types;

namespace IronBrew2.Obfuscator.Control_Flow
{
	public class CFContext
	{
		public Chunk lChunk;
		public ObfuscationSettings Settings;
		public bool Automatic = true;

		/// <summary>
		/// Applies the always-on control-flow passes to a chunk: jump bouncing,
		/// believable dead blocks, numeric constant splitting and shallow test
		/// duplication. The marker-based maximum mode still runs on top.
		/// </summary>
		public void DoAutomatic(Chunk c)
		{
			c.UpdateMappings();

			string skip = Environment.GetEnvironmentVariable("IB_CF_SKIP") ?? "";

			// 1. Bounce a fraction of the jumps through an extra hop.
			if (!skip.Contains("bounce"))
			{
				List<Instruction> jumps = c.Instructions.Where(i => i.OpCode == Opcode.Jmp).ToList();
				jumps.Shuffle();
				int bounceCount = Math.Min(jumps.Count, Math.Max(1, jumps.Count / 3));
				if (bounceCount > 0)
				{
					Bounce.DoInstructions(c, jumps.Take(bounceCount).ToList());
					c.UpdateMappings();
				}
			}

			// 2. Insert plausible dead blocks right after unconditional jumps/returns.
			if (!skip.Contains("dead"))
			{
				List<Instruction> anchors = c.Instructions
				                                .Where(i => i.OpCode == Opcode.Jmp || i.OpCode == Opcode.Return)
				                                .ToList();
				anchors.Shuffle();

				int deadCount = Math.Min(anchors.Count, Math.Max(1, c.Instructions.Count / 150));
				CFGenerator generator = new CFGenerator();

				foreach (Instruction anchor in anchors.Take(deadCount))
					generator.InsertDeadBlock(c, anchor);
			}

			// 3. Split numeric constants.
			if (!skip.Contains("num"))
				NumberMutate.DoInstructions(c, Math.Max(1, c.Instructions.Count / 60));

			// 4. Shallow test spam on a bounded window (never on the whole chunk).
			if (!skip.Contains("spam"))
			{
				List<Instruction> tests = c.Instructions
				                              .Where(i => i.OpCode == Opcode.Eq || i.OpCode == Opcode.Lt ||
				                                          i.OpCode == Opcode.Le || i.OpCode == Opcode.Test ||
				                                          i.OpCode == Opcode.TestSet)
				                              .ToList();
				tests.Shuffle();

				int spamCount = Math.Min(tests.Count, 2);
				for (int i = 0; i < spamCount; i++)
				{
					c.UpdateMappings();
					int index = c.InstructionMap[tests[i]];
					int start = Math.Max(0, index - 6);
					int count = Math.Min(c.Instructions.Count - start, 12);
					List<Instruction> window = c.Instructions.Skip(start).Take(count).ToList();
					TestSpam.DoInstructions(c, window, 1);
				}
			}

			// 5. Comparison rewrites.
			{
				List<Instruction> comparisons = c.Instructions
				                                  .Where(i => i.OpCode == Opcode.Eq || i.OpCode == Opcode.Lt ||
				                                              i.OpCode == Opcode.Le)
				                                  .ToList();
				comparisons.Shuffle();

				if (comparisons.Count > 0 && Settings?.ExperimentalControlFlow == true)
				{
					c.UpdateMappings();
					int index = c.InstructionMap[comparisons[0]];
					int start = Math.Max(0, index - 8);
					int count = Math.Min(c.Instructions.Count - start, 16);
					TestPreserve.DoInstructions(c, c.Instructions.Skip(start).Take(count).ToList());
					c.UpdateMappings();
				}

				List<Instruction> equalities = c.Instructions.Where(i => i.OpCode == Opcode.Eq).ToList();
				equalities.Shuffle();

				if (equalities.Count > 0 && !skip.Contains("eqmut"))
				{
					c.UpdateMappings();
					int index = c.InstructionMap[equalities[0]];
					int start = Math.Max(0, index - 8);
					int count = Math.Min(c.Instructions.Count - start, 16);
					EQMutate.DoInstructions(c, c.Instructions.Skip(start).Take(count).ToList());
				}
			}

			c.UpdateMappings();
		}

		public void DoChunk(Chunk c)
		{
			bool chunkHasCflow = false;
			
			Instruction CBegin = null;
			
			var Instructs = c.Instructions.ToList();
			for (var index = 0; index < Instructs.Count - 1; index++)
			{
				Instruction instr = Instructs[index];
				if (instr.OpCode == Opcode.GetGlobal && Instructs[index + 1].OpCode == Opcode.Call)
				{
					string str = ((Constant) instr.RefOperands[0]).Data.ToString();
					
					bool do_ = false;
					
					switch (str)
					{
						case "IB_MAX_CFLOW_START":
						{
							CBegin = instr;
							do_ = true;
							chunkHasCflow = true;
							break;
						}
						case "IB_MAX_CFLOW_END":
						{
							do_ = true;
							
							int cBegin = c.InstructionMap[CBegin];
							int cEnd = c.InstructionMap[instr];
							
							List<Instruction> nIns = c.Instructions.Skip(cBegin).Take(cEnd - cBegin).ToList();

							Console.WriteLine("Test Spam");
							TestSpam.DoInstructions(c, nIns);
							
							cBegin = c.InstructionMap[CBegin];
							cEnd = c.InstructionMap[instr];
							nIns = c.Instructions.Skip(cBegin).Take(cEnd - cBegin).ToList();
							
							Console.WriteLine("Bounce");
							Bounce.DoInstructions(c, nIns);

							cBegin = c.InstructionMap[CBegin];
							cEnd = c.InstructionMap[instr];
							nIns = c.Instructions.Skip(cBegin).Take(cEnd - cBegin).ToList();
							
							Console.WriteLine("Test Preserve");
							TestPreserve.DoInstructions(c, nIns);
							
							Console.WriteLine("EQ Mutate");
							EQMutate.DoInstructions(c, c.Instructions.ToList());
							
							break;
						}	
					}

					if (do_)
					{
						instr.OpCode = Opcode.Move;
						instr.A = 0;
						instr.B = 0;
						
						Instruction call = Instructs[index + 1];
						call.OpCode = Opcode.Move;
						call.A = 0;
						call.B = 0;
					}
				}
			}

			if (Automatic)
				DoAutomatic(c);
			
			TestFlip.DoInstructions(c, c.Instructions.ToList());
			
			if (chunkHasCflow)
				c.Instructions.Insert(0, new Instruction(c, Opcode.NewStack));
			
			foreach (Chunk _c in c.Functions)
				DoChunk(_c);
		}

		public void DoChunks()
		{
			new Inlining(lChunk).DoChunks();
			DoChunk(lChunk);
		}

		public CFContext(Chunk lChunk_, ObfuscationSettings settings = null)
		{
			lChunk = lChunk_;
			Settings = settings;
		}
	}
}
