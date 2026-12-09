namespace IronBrew2.Obfuscator.Encryption
{
	/// <summary>
	/// Position-dependent XOR keystream shared by the C# serializer and the
	/// generated Lua VM. Both implementations must stay bit-for-bit identical:
	/// the serializer consumes one key byte for every byte it writes, and the VM
	/// consumes one key byte for every byte it reads, in the same order.
	///
	/// Only small integers are involved so Lua 5.1 doubles reproduce the result
	/// exactly.
	/// </summary>
	public class XorKeystream
	{
		private readonly int[] _key1;
		private readonly int[] _key2;
		private readonly int _multiplier;
		private readonly int _addend;
		private int _state;
		private int _position;

		public XorKeystream(int seed, int[] key1, int[] key2, int multiplier, int addend)
		{
			_state = seed & 0xFF;
			_key1 = key1;
			_key2 = key2;
			_multiplier = multiplier;
			_addend = addend;
			_position = 0;
		}

		public byte Next()
		{
			_position++;

			_state = (_state + _key1[(_position - 1) % _key1.Length]) & 0xFF;

			int key = _state ^ _key2[(_position - 1) % _key2.Length];
			key ^= (_position * _multiplier + _addend) & 0xFF;

			return (byte) key;
		}
	}
}
