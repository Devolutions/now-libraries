using Devolutions.NowProto.Browser;

namespace Devolutions.NowProto.Tests
{
    // The encodings below are the ones now-proto-testsuite checks for the Rust implementation, so
    // both implementations agree on the wire.
    public class MsgBrowser
    {
        private static byte[] Encode(INowSerialize message)
        {
            var encoded = new byte[message.Size];
            message.Serialize(new NowWriteCursor(encoded));
            return encoded;
        }

        [Fact]
        public void Capset()
        {
            var msg = new NowMsgBrowserCapset("ab")
                .WithPromptCaps(NowBrowserPromptCaps.Permission | NowBrowserPromptCaps.JsDialog)
                with
            {
                Languages = "fr",
                HeartbeatInterval = 60,
            };

            var encoded = new byte[]
            {
                0x1E, 0x00, 0x00, 0x00, 0x20, 0x01, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x3C, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x22, 0x03, 0x00, 0x00, 0x00, 0x02, 0x66,
                0x72, 0x00, 0x02, 0x61, 0x62, 0x00
            };

            var decoded = NowTest.MessageRoundtrip(msg, encoded);

            Assert.Equal(NowBrowser.VersionMajor, decoded.VersionMajor);
            Assert.Equal(NowBrowser.VersionMinor, decoded.VersionMinor);
            Assert.Equal(60u, decoded.HeartbeatInterval);
            Assert.Equal(NowBrowser.DefaultMaxMessageSize, decoded.MaxMessageSize);
            Assert.Equal(NowBrowserPromptCaps.Permission | NowBrowserPromptCaps.JsDialog, decoded.PromptCaps);
            Assert.Equal("fr", decoded.Languages);
            Assert.Equal("ab", decoded.ClientName);
        }

        [Fact]
        public void CapsetNegotiationKeepsSharedCapabilities()
        {
            var client = new NowMsgBrowserCapset("client")
                .WithPromptCaps(NowBrowserPromptCaps.Permission | NowBrowserPromptCaps.JsDialog)
                .WithCapability(NowBrowserMessageClass.Popup, 0x1)
                with
            {
                Languages = "fr",
            };
            var server = new NowMsgBrowserCapset("server").WithPromptCaps(NowBrowserPromptCaps.JsDialog)
                with
            {
                MaxMessageSize = NowBrowser.MinMaxMessageSize,
            };

            var reply = client.Negotiate(server);

            Assert.Equal(NowBrowserPromptCaps.JsDialog, reply.PromptCaps);
            Assert.Equal(0u, reply.FlagsOf(NowBrowserMessageClass.Popup));
            Assert.Single(reply.Capabilities);
            Assert.Equal(NowBrowser.MinMaxMessageSize, reply.MaxMessageSize);
            Assert.Equal("", reply.Languages);
            Assert.Equal("server", reply.ClientName);
        }

        [Fact]
        public void CapsetNegotiationTakesTheSmallerHeartbeatAndMinorVersion()
        {
            var client = new NowMsgBrowserCapset("client") { HeartbeatInterval = 60, VersionMinor = 3 };
            var server = new NowMsgBrowserCapset("server") { HeartbeatInterval = 300 };

            var reply = client.Negotiate(server);

            Assert.Equal(60u, reply.HeartbeatInterval);
            Assert.Equal((ushort)0, reply.VersionMinor);
            Assert.Equal(300u, (client with { HeartbeatInterval = null }).Negotiate(server).HeartbeatInterval);
        }

        [Fact]
        public void CapsetNegotiationRefusesAnotherMajorVersion()
        {
            var client = new NowMsgBrowserCapset("client") { VersionMajor = 2 };

            var exception = Assert.Throws<NowProtocolException>(() => client.Negotiate(new NowMsgBrowserCapset("server")));
            Assert.Equal(NowProtocolErrorCode.ProtocolVersion, exception.NowProtocolError);
        }

        [Fact]
        public void CapsetNegotiationDropsCapabilitiesMissingTheirPrerequisites()
        {
            // Download delivery without transfer push, and notification replies without notifications.
            var client = new NowMsgBrowserCapset("client")
                .WithCapability(NowBrowserMessageClass.Download, 0x3)
                .WithCapability(NowBrowserMessageClass.Transfer, 0x1)
                .WithCapability(NowBrowserMessageClass.Notification, 0x4);
            var server = new NowMsgBrowserCapset("server")
                .WithCapability(NowBrowserMessageClass.Download, 0x3)
                .WithCapability(NowBrowserMessageClass.Transfer, 0x5)
                .WithCapability(NowBrowserMessageClass.Notification, 0x7);

            var reply = client.Negotiate(server);

            Assert.Equal(0x1u, reply.FlagsOf(NowBrowserMessageClass.Download));
            Assert.Equal(0x1u, reply.FlagsOf(NowBrowserMessageClass.Transfer));
            Assert.Equal(0u, reply.FlagsOf(NowBrowserMessageClass.Notification));
        }

        [Fact]
        public void CapsetRejectsAMessageSizeBelowTheMinimum()
        {
            var encoded = Encode(new NowMsgBrowserCapset("") { MaxMessageSize = NowBrowser.MinMaxMessageSize - 1 });

            var exception = Assert.Throws<NowDecodeException>(
                () => NowMessage.Read(new NowReadCursor(encoded)).Deserialize<NowMsgBrowserCapset>()
            );
            Assert.Equal(NowDecodeException.ErrorKind.MaxMessageSizeTooSmall, exception.Kind);
        }

        [Fact]
        public void GenericCancel()
        {
            var msg = new NowMsgBrowserCancel(NowBrowserMessageClass.Cred, 0x03, 0x8000_0001, NowBrowserCancelReason.Navigation);

            var encoded = new byte[]
            {
                0x07, 0x00, 0x00, 0x00, 0x20, 0x03, 0x00, 0x00, 0x2C, 0x03, 0x01, 0x00, 0x00, 0x80, 0x01
            };

            Assert.Equal(msg, NowTest.MessageRoundtrip(msg, encoded));
        }

        [Fact]
        public void CapsetRejectsAClassListedTwice()
        {
            var msg = new NowMsgBrowserCapset("")
            {
                Capabilities =
                [
                    new NowBrowserCapability(NowBrowserMessageClass.Prompt, 1),
                    new NowBrowserCapability(NowBrowserMessageClass.Prompt, 2),
                ],
            };
            var encoded = Encode(msg);

            var exception = Assert.Throws<NowDecodeException>(
                () => NowMessage.Read(new NowReadCursor(encoded)).Deserialize<NowMsgBrowserCapset>()
            );
            Assert.Equal(NowDecodeException.ErrorKind.DuplicateCapability, exception.Kind);
        }

        [Fact]
        public void Resync()
        {
            var encoded = new byte[] { 0x00, 0x00, 0x00, 0x00, 0x20, 0x02, 0x00, 0x00 };

            _ = NowTest.MessageRoundtrip(new NowMsgBrowserResync(), encoded);
        }

        [Fact]
        public void PermissionPrompt()
        {
            var msg = new NowMsgBrowserPromptReq(
                7,
                new NowBrowserContext(1, 2),
                new NowBrowserOrigin("https://a.b", "a.b"),
                "",
                new NowBrowserPromptPayload.Permission(
                    NowBrowserScope.Once | NowBrowserScope.Persistent,
                    [new NowBrowserPermissionRequest(NowBrowserPermission.Clipboard, false, "c", "")]
                )
            )
            {
                Flags = NowBrowserPromptFlags.UserGesture,
            };

            var encoded = new byte[]
            {
                0x38, 0x00, 0x00, 0x00, 0x22, 0x01, 0x01, 0x00, 0x07, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
                0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73,
                0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x05, 0x00, 0x00, 0x00, 0x01, 0x06, 0x00, 0x00, 0x00, 0x01, 0x63, 0x00, 0x00, 0x00
            };

            var decoded = NowTest.MessageRoundtrip(msg, encoded);

            Assert.Equal(NowBrowserPromptKind.Permission, decoded.Kind);
            Assert.Equal(NowBrowserPromptFlags.UserGesture, decoded.Flags);
            Assert.Equal(7u, decoded.RequestId);
            Assert.Equal(new NowBrowserContext(1, 2), decoded.Context);
            Assert.Equal(msg.Origin, decoded.Origin);
            Assert.True(decoded.EmbedderOrigin.IsEmpty);
            var payload = Assert.IsType<NowBrowserPromptPayload.Permission>(decoded.Payload);
            Assert.Equal(NowBrowserScope.Once | NowBrowserScope.Persistent, payload.Scopes);
            var permission = Assert.Single(payload.Permissions);
            Assert.Equal(new NowBrowserPermissionRequest(NowBrowserPermission.Clipboard, false, "c", ""), permission);
        }

        [Fact]
        public void JsPromptAndAnswer()
        {
            var request = new NowMsgBrowserPromptReq(
                3,
                new NowBrowserContext(),
                NowBrowserOrigin.Empty,
                "t",
                new NowBrowserPromptPayload.JsDialog(NowBrowserJsDialog.Prompt, "Name?", "x")
            );

            var requestEncoded = new byte[]
            {
                0x27, 0x00, 0x00, 0x00, 0x22, 0x01, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x01, 0x74, 0x00, 0x05, 0x4E, 0x61, 0x6D, 0x65, 0x3F, 0x00, 0x01, 0x78, 0x00
            };

            var decodedRequest = NowTest.MessageRoundtrip(request, requestEncoded);
            Assert.Equal(request.Payload, decodedRequest.Payload);
            Assert.Equal(NowBrowserPromptKind.JsPrompt, decodedRequest.Kind);

            var response = new NowMsgBrowserPromptRsp(3, NowBrowserDecision.Allow, new NowBrowserPromptAnswer.Text("Ada"));

            var responseEncoded = new byte[]
            {
                0x14, 0x00, 0x00, 0x00, 0x22, 0x02, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x03, 0x41, 0x64, 0x61, 0x00
            };

            var decodedResponse = NowTest.MessageRoundtrip(response, responseEncoded);
            Assert.True(decodedResponse.IsSuccess);
            Assert.Equal(NowBrowserDecision.Allow, decodedResponse.Decision);
            Assert.Equal(new NowBrowserPromptAnswer.Text("Ada"), decodedResponse.Answer(decodedRequest.Kind));
        }

        [Fact]
        public void PermissionAnswer()
        {
            var response = new NowMsgBrowserPromptRsp(
                9,
                NowBrowserDecision.Deny,
                new NowBrowserPromptAnswer.Permission(NowBrowserScope.Once, [NowBrowserDecision.Deny])
            )
            {
                Suppress = true,
            };

            var encoded = new byte[]
            {
                0x15, 0x00, 0x00, 0x00, 0x22, 0x02, 0x01, 0x00, 0x09, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x01, 0x00, 0x00, 0x00, 0x01, 0x02
            };

            var decoded = NowTest.MessageRoundtrip(response, encoded);

            Assert.True(decoded.Suppress);
            var answer = Assert.IsType<NowBrowserPromptAnswer.Permission>(decoded.Answer(NowBrowserPromptKind.Permission));
            Assert.Equal(NowBrowserScope.Once, answer.Scope);
            Assert.Equal([NowBrowserDecision.Deny], answer.Answers);
        }

        [Fact]
        public void ErrorResponseReadsAsDismissed()
        {
            var response = NowMsgBrowserPromptRsp.FromError(
                4,
                new NowProtocolException(NowProtocolErrorCode.NotImplemented)
            );

            var encoded = new byte[]
            {
                0x0F, 0x00, 0x00, 0x00, 0x22, 0x02, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00,
                0x07, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
            };

            var decoded = NowTest.MessageRoundtrip(response, encoded);

            Assert.False(decoded.IsSuccess);
            Assert.Equal(NowBrowserDecision.Dismiss, decoded.Decision);
            var exception = Assert.Throws<NowProtocolException>(() => decoded.ThrowIfError());
            Assert.Equal(NowProtocolErrorCode.NotImplemented, exception.NowProtocolError);
            Assert.Equal(NowBrowserPromptAnswer.None.Instance, decoded.Answer(NowBrowserPromptKind.Permission));
        }

        [Fact]
        public void UnexpectedAnswerPayloadIsRejected()
        {
            // A JavaScript prompt that was denied carries no text.
            var response = new NowMsgBrowserPromptRsp(3, NowBrowserDecision.Deny, new NowBrowserPromptAnswer.Text("Ada"));

            var exception = Assert.Throws<NowDecodeException>(() => response.Answer(NowBrowserPromptKind.JsPrompt));
            Assert.Equal(NowDecodeException.ErrorKind.UnexpectedAnswerPayload, exception.Kind);
        }

        [Fact]
        public void AllowedAnswersMissingTheirPayloadAreRejected()
        {
            var empty = new NowMsgBrowserPromptRsp(1, NowBrowserDecision.Allow, NowBrowserPromptAnswer.None.Instance);
            var denied = new NowMsgBrowserPromptRsp(1, NowBrowserDecision.Deny, NowBrowserPromptAnswer.None.Instance);

            Assert.Throws<NowDecodeException>(() => empty.Answer(NowBrowserPromptKind.Permission));
            Assert.Throws<NowDecodeException>(() => empty.Answer(NowBrowserPromptKind.JsPrompt));
            Assert.Throws<NowDecodeException>(() => empty.Answer(NowBrowserPromptKind.HttpAuth));
            Assert.Equal(NowBrowserPromptAnswer.None.Instance, empty.Answer(NowBrowserPromptKind.JsConfirm));
            Assert.Equal(NowBrowserPromptAnswer.None.Instance, denied.Answer(NowBrowserPromptKind.JsPrompt));
            Assert.Throws<NowDecodeException>(() => denied.Answer(NowBrowserPromptKind.Permission));
        }

        [Fact]
        public void CredentialsLeaveThePasswordOutOfTheirText()
        {
            var answer = new NowBrowserPromptAnswer.Credentials("ada", "secret");

            Assert.DoesNotContain("secret", answer.ToString());
            Assert.Contains("ada", answer.ToString());
        }

        [Fact]
        public void Cancel()
        {
            var msg = new NowMsgBrowserPromptCancel(5, NowBrowserCancelReason.Navigation);

            var encoded = new byte[] { 0x05, 0x00, 0x00, 0x00, 0x22, 0x03, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00, 0x01 };

            var decoded = NowTest.MessageRoundtrip(msg, encoded);

            Assert.Equal(msg, decoded);
        }

        [Fact]
        public void ReusedChannelMessages()
        {
            _ = NowTest.MessageRoundtrip(
                new NowMsgChannelHeartbeat(),
                [0x00, 0x00, 0x00, 0x00, 0x10, 0x02, 0x00, 0x00]
            );

            var close = NowMsgChannelClose.Error(new NowProtocolException(NowProtocolErrorCode.ProtocolVersion));
            var decoded = NowTest.MessageRoundtrip(
                close,
                [0x0A, 0x00, 0x00, 0x00, 0x10, 0x03, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00]
            );
            Assert.False(decoded.IsGraceful);
        }

        [Fact]
        public void UnknownClassIsKeptAsEncoded()
        {
            var bytes = new byte[] { 0x02, 0x00, 0x00, 0x00, 0x23, 0x01, 0x00, 0x00, 0xAA, 0xBB };

            var view = NowMessage.Read(new NowReadCursor(bytes));

            Assert.Equal(NowBrowserMessageClass.Popup, view.MessageClass);
            Assert.Equal(1, view.MessageKind);
            Assert.Equal(new byte[] { 0xAA, 0xBB }, view.Body.ToArray());
            Assert.Throws<NowDecodeException>(() => view.Deserialize<NowMsgBrowserPromptReq>());
        }

        [Fact]
        public void UnknownPromptKindKeepsItsPayload()
        {
            var msg = new NowMsgBrowserPromptReq(
                1,
                new NowBrowserContext(),
                NowBrowserOrigin.Empty,
                "",
                new NowBrowserPromptPayload.Other((NowBrowserPromptKind)0x0100, [0x01, 0x02])
            );

            var decoded = NowMessage.Read(new NowReadCursor(Encode(msg))).Deserialize<NowMsgBrowserPromptReq>();

            var payload = Assert.IsType<NowBrowserPromptPayload.Other>(decoded.Payload);
            Assert.Equal((NowBrowserPromptKind)0x0100, payload.Kind);
            Assert.Equal(new byte[] { 0x01, 0x02 }, payload.Payload);
        }

        [Fact]
        public void TruncatedMessageIsRejected()
        {
            var bytes = new byte[] { 0x05, 0x00, 0x00, 0x00, 0x22, 0x03, 0x00, 0x00, 0x05 };

            Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(bytes)));
        }

        [Fact]
        public void ListCountLargerThanTheMessageIsRejected()
        {
            // A capset announcing 63 capabilities in a body that holds none.
            var bytes = new byte[]
            {
                0x13, 0x00, 0x00, 0x00, 0x20, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x3F, 0x00, 0x00
            };

            var exception = Assert.Throws<NowDecodeException>(
                () => NowMessage.Read(new NowReadCursor(bytes)).Deserialize<NowMsgBrowserCapset>()
            );
            Assert.Equal(NowDecodeException.ErrorKind.ListCountExceedsMessage, exception.Kind);
        }
    }
}