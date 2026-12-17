// Copyright (c) 2025 SIL Global
// This software is licensed under the MIT License (http://opensource.org/licenses/MIT)

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Icu.Collation;

namespace SIL.WritingSystems
{
	public class IcuRulesCollator : ICollator
	{
		// Every collator created, so DisposeCollators can dispose the live ones before ICU is cleaned up.
		// Weak, so a collator nobody uses any more (e.g. one belonging to a closed project's writing
		// system) is collected and its ICU memory freed instead of being kept until shutdown.
		private static readonly List<WeakReference<IcuRulesCollator>> _createdCollators = new List<WeakReference<IcuRulesCollator>>();
		private static int _pruneAt = 16;
		private static bool _collatorsCreated;

		private RuleBasedCollator _collator;

		public IcuRulesCollator(string rules)
		{
			try
			{
				lock (_createdCollators)
				{
					_collator = new RuleBasedCollator(LdmlCollationParser.ReplaceUnicodeEscapesForIcu(rules));
					if (_createdCollators.Count >= _pruneAt)
					{
						_createdCollators.RemoveAll(r => !r.TryGetTarget(out _));
						_pruneAt = Math.Max(16, _createdCollators.Count * 2);
					}
					_createdCollators.Add(new WeakReference<IcuRulesCollator>(this));
					_collatorsCreated = true;
				}
			}
			catch (DllNotFoundException e)
			{
				throw new DllNotFoundException("IcuRulesCollator requires the ICU dlls to be present", e);
			}
		}

		internal static void DisposeCollators()
		{
			bool collatorsCreated;
			lock (_createdCollators)
			{
				foreach (var reference in _createdCollators)
				{
					if (!reference.TryGetTarget(out var icuRulesCollator))
						continue;
					var collator = icuRulesCollator._collator;
					icuRulesCollator._collator = null;
					collator?.Dispose();
				}

				_createdCollators.Clear();
				_pruneAt = 16;
				collatorsCreated = _collatorsCreated;
				_collatorsCreated = false;
			}

			if (!collatorsCreated)
				return;

			// Unreferenced collators close their ICU collator in a finalizer. Run pending ones now:
			// the application cleans up ICU after Sldr.Cleanup, and ICU must not be called after that.
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		public static bool ValidateSortRules(string rules, out string message)
		{
			var errorInfo = Collator.CheckRules(LdmlCollationParser.ReplaceUnicodeEscapesForIcu(rules));
			if (errorInfo != null)
			{
				message =
					$"Invalid ICU rules (Line: {errorInfo.Line}, Column: {errorInfo.Offset}).";
				return false;
			}
			message = null;
			return true;
		}

		public SortKey GetSortKey(string source)
		{
			return _collator.GetSortKey(source);
		}

		///<summary>Compares two strings and returns a value indicating whether one is less than,
		/// equal to, or greater than the other.</summary>
		///
		///<returns>Less than zero when string1 is less than string2.
		///  Zero when string1 equals string2.
		///  Greater than zero when string1 is greater than string2.
		///</returns>
		///
		///<param name="string1">The first string to compare.</param>
		///<param name="string2">The second object to compare.</param>
		public int Compare(string string1, string string2)
		{
			return _collator.Compare(string1, string2);
		}

		public int Compare(object x, object y)
		{
			return Compare((string) x, (string) y);
		}
	}
}
