using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using OpalShell.Core;

namespace OpalShell.Core.Tests;

public class WebFailureTests
{
    const string Secret = "calendar.example/private-1234";

    public static TheoryData<Exception, string> Failures => new()
    {
        { new HttpRequestException(Secret, null, HttpStatusCode.NotFound), "the service answers 404" },
        { new HttpRequestException(HttpRequestError.NameResolutionError, Secret, new SocketException((int)SocketError.HostNotFound)), "HttpRequestException (NameResolutionError, HostNotFound 11001)" },
        { new HttpRequestException(HttpRequestError.ConnectionError, Secret, new SocketException((int)SocketError.AddressAlreadyInUse)), "HttpRequestException (ConnectionError, AddressAlreadyInUse 10048)" },
        { new HttpRequestException(HttpRequestError.SecureConnectionError, Secret, new AuthenticationException(Secret, new Win32Exception(unchecked((int)0x80090325)))), "HttpRequestException (SecureConnectionError, AuthenticationException, Windows error 0x80090325)" },
        { new HttpRequestException(Secret, new IOException(Secret)), "HttpRequestException (IOException)" },
        { new HttpRequestException(Secret), "HttpRequestException" },
        { new TaskCanceledException(Secret), "TaskCanceledException" },
    };

    [Theory, MemberData(nameof(Failures), DisableDiscoveryEnumeration = true)]
    public void Says_the_kind_of_failure_but_not_the_message(Exception failure, string expected) => Assert.Equal(expected, WebFailure.Describe(failure));
}
