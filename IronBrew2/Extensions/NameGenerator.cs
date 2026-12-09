using System;
using System.Text;

namespace IronBrew2.Extensions
{
	public static class NameGenerator
	{
		private const string Alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";

		public static string Next(int minLength = 6, int maxLength = 12)
		{
			int length = RandomSource.Next(minLength, maxLength + 1);
			StringBuilder sb = new StringBuilder(length);

			for (int i = 0; i < length; i++)
				sb.Append(Alphabet[RandomSource.Next(Alphabet.Length)]);

			return sb.ToString();
		}

		public static string Next(string prefix) =>
			prefix + Next();
	}
}
