using System.Diagnostics;
using System.Net;
using NUnit.Framework;
using SIL.Network;

namespace SIL.Tests.Network
{
	[TestFixture]
	public class RobustNetworkOperationTests
	{
		[Test, Ignore("Run by hand")]
		public void DoHttpGetAndGetProxyInfo_404()
		{
			var gotProxy = RobustNetworkOperation.DoHttpGetAndGetProxyInfo(
				"http://hg.palaso.org/", out _, out _, out _, s => Debug.WriteLine(s));
			Assert.That(gotProxy, Is.False); // ... or throws.
		}

		[Test]
		public void DoHttpGetAndGetProxyInfo_NoProxy_ReturnsFalse()
		{
			try
			{
				var gotProxy = RobustNetworkOperation.DoHttpGetAndGetProxyInfo(
					"https://sil.org/", out _, out _, out _, s => Debug.WriteLine(s),
					RobustNetworkOperation.kBrowserCompatibleUserAgent);
				Assert.That(gotProxy, Is.False);
			}
			catch (WebException e) when (IsTransientNetworkFailure(e))
			{
				// A transient failure reaching the live site this test hits says nothing about
				// whether this code's proxy detection works, so don't fail CI over it.
				Assert.Ignore($"https://sil.org/ was not reachable: {e.Message}");
			}
		}

		/// <summary>
		/// Whether a WebException says the server (or the path to it) is temporarily unavailable,
		/// rather than something wrong with the request this code made.
		/// </summary>
		private static bool IsTransientNetworkFailure(WebException e)
		{
			if (e.Response is HttpWebResponse { StatusCode: >= HttpStatusCode.InternalServerError })
				return true;
			return e.Status switch
			{
				WebExceptionStatus.Timeout => true,
				WebExceptionStatus.ConnectFailure => true,
				WebExceptionStatus.NameResolutionFailure => true,
				WebExceptionStatus.SendFailure => true,
				WebExceptionStatus.ReceiveFailure => true,
				WebExceptionStatus.KeepAliveFailure => true,
				WebExceptionStatus.PipelineFailure => true,
				WebExceptionStatus.ConnectionClosed => true,
				_ => false
			};
		}
	}
}
