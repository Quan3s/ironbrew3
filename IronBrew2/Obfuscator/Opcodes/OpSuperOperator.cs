using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using IronBrew2.Bytecode_Library.IR;
using IronBrew2.Extensions;

namespace IronBrew2.Obfuscator.Opcodes
{
	public class OpSuperOperator : VOpcode
	{
		public VOpcode[] SubOpcodes;

		public override bool IsInstruction(Instruction instruction) =>
			false;

		public bool IsInstruction(List<Instruction> instructions)
		{
			if (instructions.Count != SubOpcodes.Length)
				return false;

			for (int i = 0; i < SubOpcodes.Length; i++)
			{
				if (SubOpcodes[i] is OpMutated mut)
				{
					if (!mut.Mutated.IsInstruction(instructions[i]))
						return false;
				}
				
				else if (!SubOpcodes[i].IsInstruction(instructions[i]))
					return false;
			}

			return true;
		}

		public override string GetObfuscated(ObfuscationContext context)
		{
			string s = "";
			List<string> locals = new List<string>();
			
			for (var index = 0; index < SubOpcodes.Length; index++)
			{
				var subOpcode = SubOpcodes[index];
				string s2 = subOpcode.GetObfuscated(context);
				
				Regex reg = new Regex("local(.*?)[;=]");
				foreach (Match m in reg.Matches(s2))
				{
					string loc = m.Groups[1].Value.Replace(" ", "");
					if (!locals.Contains(loc))
						locals.Add(loc);
					
					if (!m.Value.Contains(";"))
						s2 = s2.Replace($"local{m.Groups[1].Value}", loc);
					else 
						s2 = s2.Replace($"local{m.Groups[1].Value};", "");
				}

				s += s2;

				if (index + 1 < SubOpcodes.Length)
					s += StepSeparator();
			}

			foreach (string l in locals)
				s = "local " + l + ';' + s;
				
			return HandlerMorpher.Morph(s);
		}

		/// <summary>
		/// Random equivalent spelling of the instruction-advance step between
		/// fused handlers. The old fixed delimiter made super operators trivial
		/// to split apart with a single string search.
		/// </summary>
		private static string StepSeparator()
		{
			switch (RandomSource.Next(6))
			{
				case 0:
					return "InstrPoint=InstrPoint+1;Inst=Instr[InstrPoint];";
				case 1:
					return "InstrPoint=1+InstrPoint;Inst=Instr[InstrPoint];";
				case 2:
					return "InstrPoint=InstrPoint+(2-1);Inst=Instr[InstrPoint];";
				case 3:
					return "do InstrPoint=InstrPoint+1 end;Inst=Instr[InstrPoint];";
				case 4:
					return "InstrPoint=InstrPoint+1;Inst=Instr[InstrPoint+0];";
				default:
					return "InstrPoint=InstrPoint+1;Inst=(Instr)[InstrPoint];";
			}
		}
	}
}