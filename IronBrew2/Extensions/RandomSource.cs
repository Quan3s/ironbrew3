using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace IronBrew2.Extensions
{
	/// <summary>
	/// An independent HMAC-DRBG stream. Used to derive per-function randomness
	/// so one function's layout does not depend on any other pass or function.
	/// </summary>
	public sealed class RandomStream
	{
		private readonly byte[] _key;
		private ulong _counter;
		private byte[] _block = Array.Empty<byte>();
		private int _index;

		internal RandomStream(byte[] key)
		{
			_key = key;
		}

		private byte NextByte()
		{
			if (_index >= _block.Length)
			{
				byte[] counter = new byte[8];
				for (int i = 0; i < 8; i++)
					counter[i] = (byte) (_counter >> (8 * i));

				_counter++;

				using HMACSHA256 hmac = new HMACSHA256(_key);
				_block = hmac.ComputeHash(counter);
				_index = 0;
			}

			return _block[_index++];
		}

		public ulong NextUInt64()
		{
			ulong value = 0;
			for (int i = 0; i < 8; i++)
				value |= (ulong) NextByte() << (8 * i);

			return value;
		}

		public int Next(int maxValue) =>
			maxValue <= 0 ? 0 : (int) (NextUInt64() % (ulong) maxValue);

		public int Next(int minValue, int maxValue) =>
			maxValue <= minValue ? minValue : minValue + (int) (NextUInt64() % (ulong) (maxValue - minValue));

		public void Shuffle<T>(IList<T> list)
		{
			for (int i = 0; i < list.Count; i++)
			{
				int j = i + (int) (NextUInt64() % (ulong) (list.Count - i));
				T tmp = list[i];
				list[i] = list[j];
				list[j] = tmp;
			}
		}
	}

	/// <summary>
	/// Shared randomness for every obfuscation pass, backed by HMAC-DRBG.
	/// The seed is an arbitrary string (hashed with SHA-256), so mixed case,
	/// digits and punctuation are all valid. Reseed via the CLI --seed option.
	/// </summary>
	public static class RandomSource
	{
		private static readonly object _lock = new object();

		private static byte[] _masterKey;
		private static RandomStream _stream;
		private static ulong _currentSeed;
		private static string _currentSeedText;

		static RandomSource()
		{
			byte[] bytes = RandomNumberGenerator.GetBytes(8);
			Reseed(BitConverter.ToUInt64(bytes, 0));
		}

		public static ulong CurrentSeed
		{
			get { lock (_lock) return _currentSeed; }
		}

		public static string CurrentSeedText
		{
			get { lock (_lock) return _currentSeedText; }
		}

		private static void SetKey(byte[] key, ulong seedValue, string text)
		{
			_masterKey = key;
			_currentSeed = seedValue;
			_currentSeedText = text;
			_stream = new RandomStream(key);
		}

		public static void Reseed(ulong seed)
		{
			lock (_lock)
			{
				byte[] bytes = new byte[8];
				for (int i = 0; i < 8; i++)
					bytes[i] = (byte) (seed >> (8 * i));

				SetKey(SHA256.HashData(bytes), seed, "0x" + seed.ToString("X16"));
			}
		}

		/// <summary>
		/// Reseeds from an arbitrary string. The original text is kept for build
		/// logs; the HMAC-DRBG master key is its SHA-256 hash.
		/// </summary>
		public static void Reseed(string seedText)
		{
			lock (_lock)
			{
				byte[] key = SHA256.HashData(Encoding.UTF8.GetBytes(seedText ?? ""));
				SetKey(key, BitConverter.ToUInt64(key, 0), seedText);
			}
		}

		/// <summary>Creates an independent deterministic stream for a label.</summary>
		public static RandomStream Fork(string label)
		{
			lock (_lock)
			{
				using HMACSHA256 hmac = new HMACSHA256(_masterKey);
				return new RandomStream(hmac.ComputeHash(Encoding.UTF8.GetBytes(label ?? "")));
			}
		}

		public static ulong HashSeed(string value)
		{
			byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(value ?? ""));
			return BitConverter.ToUInt64(hash, 0);
		}

		/// <summary>Generates a printable mixed-character seed.</summary>
		public static string GenerateSeedString(int length = 16)
		{
			const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!@#$%^&*()-_=+[]{};:,.?/~";
			StringBuilder builder = new StringBuilder(length);

			for (int i = 0; i < length; i++)
				builder.Append(alphabet[Next(alphabet.Length)]);

			return builder.ToString();
		}

		/// <summary>Derives a child seed for nested VM layers.</summary>
		public static ulong Derive(ulong seed, int index) =>
			unchecked(seed * 6364136223846793005UL + (ulong) (index + 1) * 1442695040888963407UL);

		public static int Next(int maxValue)
		{
			lock (_lock) return _stream.Next(maxValue);
		}

		public static int Next(int minValue, int maxValue)
		{
			lock (_lock) return _stream.Next(minValue, maxValue);
		}

		public static double NextDouble()
		{
			lock (_lock) return (_stream.NextUInt64() >> 11) * (1.0 / 9007199254740992.0);
		}

		public static void Shuffle<T>(IList<T> list)
		{
			lock (_lock) _stream.Shuffle(list);
		}

		public static T Pick<T>(IList<T> list) =>
			list[Next(list.Count)];
	}
}
