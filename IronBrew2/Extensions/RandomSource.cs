using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace IronBrew2.Extensions
{
	/// <summary>
	/// Shared randomness for every obfuscation pass. Seeded from the OS CSPRNG by
	/// default so two builds never share the same layout, and lock-protected so
	/// parallel passes cannot corrupt the generator state.
	/// </summary>
	public static class RandomSource
	{
		private static readonly object _lock = new object();
		private static Random _random = CreateRandom();

		/// <summary>The seed used by the current generator (for build logs).</summary>
		public static int CurrentSeed { get; private set; }

		private static Random CreateRandom()
		{
			byte[] seed = RandomNumberGenerator.GetBytes(8);
			int value = BitConverter.ToInt32(seed, 0);
			CurrentSeed = value;
			return new Random(value);
		}

		/// <summary>
		/// Reseeds the generator. Used by the CLI's --seed option to make a
		/// build reproducible; not used for obfuscation security.
		/// </summary>
		public static void Reseed(int seed)
		{
			lock (_lock)
			{
				CurrentSeed = seed;
				_random = new Random(seed);
			}
		}

		public static int Next(int maxValue)
		{
			lock (_lock)
				return _random.Next(maxValue);
		}

		public static int Next(int minValue, int maxValue)
		{
			lock (_lock)
				return _random.Next(minValue, maxValue);
		}

		public static double NextDouble()
		{
			lock (_lock)
				return _random.NextDouble();
		}

		public static void Shuffle<T>(IList<T> list)
		{
			lock (_lock)
			{
				for (int i = 0; i < list.Count; i++)
				{
					int j = _random.Next(i, list.Count);
					T tmp = list[i];
					list[i] = list[j];
					list[j] = tmp;
				}
			}
		}

		public static T Pick<T>(IList<T> list) =>
			list[Next(list.Count)];
	}
}
