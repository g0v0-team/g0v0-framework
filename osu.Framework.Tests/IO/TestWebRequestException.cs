// Copyright (c) GooGuTeam. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using NUnit.Framework;
using osu.Framework.IO.Network;
using WebRequest = osu.Framework.IO.Network.WebRequest;

namespace osu.Framework.Tests.IO
{
    [TestFixture]
    public class TestWebRequestException
    {
        [Test]
        public void TestRemainsCatchableAsWebException()
        {
            var exception = new WebRequestException("https://example.com/api", HttpStatusCode.NotFound, "not found");

            Assert.Multiple(() =>
            {
                Assert.IsInstanceOf<WebException>(exception);
                Assert.AreEqual("https://example.com/api", exception.Url);
            });
        }

        [Test]
        public void TestClientError([Values(400, 401, 403, 404, 422, 429)] int statusCode)
        {
            var exception = new WebRequestException("https://example.com/api", (HttpStatusCode)statusCode, "client error");

            Assert.Multiple(() =>
            {
                Assert.AreEqual((HttpStatusCode)statusCode, exception.StatusCode);
                Assert.IsFalse(exception.IsServerError, "4xx responses are not server errors");
                Assert.IsFalse(exception.IsConnectivityFailure, "a received response proves connectivity");
                Assert.AreEqual(WebExceptionStatus.ProtocolError, exception.Status);
            });
        }

        [Test]
        public void TestServerError([Values(500, 502, 503, 504)] int statusCode)
        {
            var exception = new WebRequestException("https://example.com/api", (HttpStatusCode)statusCode, "server error");

            Assert.Multiple(() =>
            {
                Assert.IsTrue(exception.IsServerError);
                Assert.IsFalse(exception.IsConnectivityFailure);
            });
        }

        [Test]
        public void TestConnectivityFailure([Values(
                                                WebExceptionStatus.Timeout,
                                                WebExceptionStatus.ConnectFailure,
                                                WebExceptionStatus.NameResolutionFailure,
                                                WebExceptionStatus.ConnectionClosed,
                                                WebExceptionStatus.ReceiveFailure,
                                                WebExceptionStatus.SecureChannelFailure)]
                                            WebExceptionStatus status)
        {
            var exception = new WebRequestException("https://example.com/api", status, "failure");

            Assert.Multiple(() =>
            {
                Assert.IsTrue(exception.IsConnectivityFailure);
                Assert.IsFalse(exception.IsServerError);
                Assert.IsNull(exception.StatusCode);
                Assert.AreEqual(status, exception.Status);
            });
        }

        [Test]
        public void TestServerErrorUpperBoundary()
        {
            Assert.Multiple(() =>
            {
                Assert.IsTrue(new WebRequestException("https://example.com/api", (HttpStatusCode)599, "boundary").IsServerError, "599 is the last 5xx code");
                Assert.IsFalse(new WebRequestException("https://example.com/api", (HttpStatusCode)600, "not a real status code").IsServerError, "600 is not a 5xx code");
            });
        }

        /// <summary>
        /// Transport failures which could not be classified further must still count as connectivity failures,
        /// as consumers treat anything else as the server rejecting the request (e.g. by discarding credentials).
        /// </summary>
        [Test]
        public void TestUnclassifiedTransportFailureIsConnectivityFailure([Values(WebExceptionStatus.UnknownError, WebExceptionStatus.ProtocolError, WebExceptionStatus.SendFailure)] WebExceptionStatus status)
        {
            var exception = new WebRequestException("https://example.com/api", status, "failure");

            Assert.Multiple(() =>
            {
                Assert.IsTrue(exception.IsConnectivityFailure, $"{status} without a response must count as a connectivity failure");
                Assert.IsFalse(exception.IsServerError);
            });
        }

        /// <summary>
        /// A failure thrown by the caller's own code (here <see cref="WebRequest.PrePerform"/>) must surface as itself,
        /// even when the request token is already cancelled - it is not an abort.
        /// </summary>
        [Test]
        public void TestCallerFailureIsNotSwallowedByCancelledToken()
        {
            var request = new PrePerformThrowingWebRequest("https://example.com/api");
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            Exception? failedException = null;
            request.Failed += e => failedException = e;

            var token = cancellation.Token;
            Assert.ThrowsAsync<InvalidOperationException>(() => request.PerformAsync(token));
            Assert.IsInstanceOf<InvalidOperationException>(failedException);
        }

        private class PrePerformThrowingWebRequest : WebRequest
        {
            public PrePerformThrowingWebRequest(string url)
                : base(url)
            {
            }

            protected override void PrePerform() => throw new InvalidOperationException("caller's own failure");
        }

        /// <summary>
        /// A proxy which refuses to tunnel a request answers with its own status code, but the server itself was never reached.
        /// </summary>
        [Test]
        public void TestProxyTunnelFailureIsConnectivityFailure([Values(403, 407, 502)] int proxyStatusCode)
        {
            var exception = classify(new HttpRequestException(HttpRequestError.ProxyTunnelError, "The proxy tunnel request failed.", statusCode: (HttpStatusCode)proxyStatusCode));

            Assert.Multiple(() =>
            {
                Assert.IsNull(exception.StatusCode, "the proxy's status code is not the server's");
                Assert.IsTrue(exception.IsConnectivityFailure);
                Assert.IsFalse(exception.IsServerError);
                Assert.AreEqual(WebExceptionStatus.RequestProhibitedByProxy, exception.Status);
            });
        }

        [Test]
        public void TestStatusCodeFromHttpStackIsKept()
        {
            var exception = classify(new HttpRequestException("Response status code does not indicate success.", null, HttpStatusCode.ServiceUnavailable));

            Assert.Multiple(() =>
            {
                Assert.AreEqual(HttpStatusCode.ServiceUnavailable, exception.StatusCode);
                Assert.IsTrue(exception.IsServerError);
                Assert.IsFalse(exception.IsConnectivityFailure);
            });
        }

        [Test]
        public void TestNameResolutionFailureFromHttpStack()
        {
            var exception = classify(new HttpRequestException(HttpRequestError.NameResolutionError, "No such host is known."));

            Assert.Multiple(() =>
            {
                Assert.IsNull(exception.StatusCode);
                Assert.IsTrue(exception.IsConnectivityFailure);
                Assert.AreEqual(WebExceptionStatus.NameResolutionFailure, exception.Status);
            });
        }

        /// <summary>
        /// A request abandoned by its consumer is not a failure of the network, so it must not be treated as one.
        /// </summary>
        [Test]
        public void TestCancelledRequestIsNotConnectivityFailure()
        {
            var exception = new WebRequestException("https://example.com/api", WebExceptionStatus.RequestCanceled, "aborted by user");

            Assert.Multiple(() =>
            {
                Assert.IsFalse(exception.IsConnectivityFailure);
                Assert.IsFalse(exception.IsServerError);
            });
        }

        /// <summary>
        /// Fails a request with <paramref name="failure"/> as raised by the HTTP stack, and returns what the request surfaced.
        /// </summary>
        private static WebRequestException classify(Exception failure)
        {
            using var request = new FailingWebRequest();

            Exception? reported = null;
            request.Failed += e => reported = e;

            // ReSharper disable once AccessToDisposedClosure
            var thrown = Assert.Throws<WebRequestException>(() => request.Fail(failure))!;

            Assert.AreSame(thrown, reported);
            Assert.AreSame(failure, thrown.InnerException);
            Assert.AreEqual(request.Url, thrown.Url);

            return thrown;
        }

        private class FailingWebRequest : WebRequest
        {
            public FailingWebRequest()
                : base("https://example.com/api")
            {
            }

            public void Fail(Exception failure) => _ = Complete(failure);
        }
    }
}
