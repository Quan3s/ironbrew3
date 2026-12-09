using System;
using System.Collections.Generic;

namespace IronBrew2.Extensions
{
	public static class IEnumerableExtensions
	{
		public static void Shuffle<T>(this IList<T> list) =>
			RandomSource.Shuffle(list);

		public static void Swap<T>(this IList<T> list, int i, int j)
		{
			var temp = list[i];
			list[i] = list[j];
			list[j] = temp;
		}

		public static T Random<T>(this IList<T> list) =>
			RandomSource.Pick(list);
	}
}
