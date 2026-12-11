using System;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace SIL.WritingSystems.Tests
{
	[TestFixture]
	[NonParallelizable]
	public class IcuRulesCollatorTests
	{
		[MethodImpl(MethodImplOptions.NoInlining)]
		private static WeakReference CreateUnreferencedCollator()
		{
			var collator = new IcuRulesCollator("&b < a");
			Assert.That(collator.Compare("a", "b"), Is.GreaterThan(0));
			return new WeakReference(collator);
		}

		[Test]
		public void Collator_NoLongerReferenced_IsGarbageCollected()
		{
			var collator = CreateUnreferencedCollator();

			for (var i = 0; i < 3 && collator.IsAlive; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			Assert.That(collator.IsAlive, Is.False,
				"an IcuRulesCollator nobody references must be collectable, or its ICU collator leaks");
		}

		[Test]
		public void DisposeCollators_CollatorStillReferenced_DisposesIt()
		{
			var collator = new IcuRulesCollator("&b < a");
			Assert.That(collator.Compare("a", "b"), Is.GreaterThan(0));

			IcuRulesCollator.DisposeCollators();

			Assert.That(() => collator.Compare("a", "b"), Throws.Exception,
				"a collator alive at shutdown must be disposed before ICU is cleaned up");
		}

		[Test]
		public void DisposeCollators_AfterUnreferencedCollatorsWereCollected_DisposesTheRest()
		{
			CreateUnreferencedCollator();
			GC.Collect();
			var alive = new IcuRulesCollator("&b < a");

			Assert.That(() => IcuRulesCollator.DisposeCollators(), Throws.Nothing);
			Assert.That(() => alive.Compare("a", "b"), Throws.Exception);
			Assert.That(new IcuRulesCollator("&b < a").Compare("a", "b"), Is.GreaterThan(0),
				"collators created after DisposeCollators work");
		}
	}
}
