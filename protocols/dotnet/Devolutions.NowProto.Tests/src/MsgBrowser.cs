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
                0x1F, 0x00, 0x00, 0x00, 0x20, 0x01, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x3C, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x05, 0x22, 0x03, 0x00, 0x00, 0x00, 0x02,
                0x66, 0x72, 0x00, 0x02, 0x61, 0x62, 0x00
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
            Assert.Equal(NowBrowser.VersionMinor, reply.VersionMinor);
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
        public void CapsetNegotiationNeedsADeliveryForFilePickers()
        {
            // File open (0x4), folder (0x8), save (0x10) and write (0x4000), with stream delivery
            // (0x1000) over transfer reads (0x1) only: nothing can be written, so save and write go.
            var client = new NowMsgBrowserCapset("client")
                .WithCapability(NowBrowserMessageClass.Picker, 0x501C)
                .WithCapability(NowBrowserMessageClass.Transfer, 0x1);
            Assert.Equal(0x100Cu, client.Negotiate(client).FlagsOf(NowBrowserMessageClass.Picker));

            // Without transfer reads, stream delivery goes, and every picker needing a delivery with it.
            client = client.WithCapability(NowBrowserMessageClass.Transfer, 0);
            Assert.Equal(0u, client.Negotiate(client).FlagsOf(NowBrowserMessageClass.Picker));

            // Drive delivery (0x2000) serves them all.
            client = client.WithCapability(NowBrowserMessageClass.Picker, 0x601C);
            Assert.Equal(0x601Cu, client.Negotiate(client).FlagsOf(NowBrowserMessageClass.Picker));
        }

        [Fact]
        public void CapsetReplyCheckAcceptsTheNegotiatedReplyOnly()
        {
            var client = new NowMsgBrowserCapset("client")
                .WithPromptCaps(NowBrowserPromptCaps.Permission | NowBrowserPromptCaps.JsDialog)
                with
            {
                Languages = "fr",
                HeartbeatInterval = 60,
            };
            var server = new NowMsgBrowserCapset("server").WithPromptCaps((NowBrowserPromptCaps)0x0FFF);
            var reply = client.Negotiate(server);
            client.CheckReply(reply);

            NowMsgBrowserCapset[] invalid =
            [
                reply.WithPromptCaps(NowBrowserPromptCaps.HttpAuth),
                reply with { Languages = "en" },
                reply with { MaxMessageSize = NowBrowser.DefaultMaxMessageSize + 1 },
                reply with { HeartbeatInterval = 61 },
                reply with { HeartbeatInterval = null },
                reply with { VersionMinor = (ushort)(NowBrowser.VersionMinor + 1) },
                // Notification replies (0x4) without notifications.
                reply with { Capabilities = [new NowBrowserCapability(NowBrowserMessageClass.Notification, 0x4)] },
            ];
            client = client.WithCapability(NowBrowserMessageClass.Notification, 0x4);
            foreach (var invalidReply in invalid)
            {
                var exception = Assert.Throws<NowProtocolException>(() => client.CheckReply(invalidReply));
                Assert.Equal(NowProtocolErrorCode.InvalidRequest, exception.NowProtocolError);
            }
        }

        [Fact]
        public void CapsetRejectsAMessageSizeBelowTheMinimum()
        {
            var encodeException = Assert.Throws<NowEncodeException>(
                () => Encode(new NowMsgBrowserCapset("") { MaxMessageSize = NowBrowser.MinMaxMessageSize - 1 })
            );
            Assert.Equal(NowEncodeException.ErrorKind.MaxMessageSizeTooSmall, encodeException.Kind);

            // maxMessageSize is at offset 16, after the header and three fields.
            var encoded = Encode(new NowMsgBrowserCapset(""));
            BitConverter.TryWriteBytes(encoded.AsSpan(16, 4), NowBrowser.MinMaxMessageSize - 1);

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
            var encodeException = Assert.Throws<NowEncodeException>(() => Encode(msg));
            Assert.Equal(NowEncodeException.ErrorKind.DuplicateCapability, encodeException.Kind);

            // The second capability's class byte is at offset 32 (after two 1-byte record length prefixes).
            var encoded = Encode(
                msg with
                {
                    Capabilities =
                    [
                        new NowBrowserCapability(NowBrowserMessageClass.Prompt, 1),
                        new NowBrowserCapability(NowBrowserMessageClass.Popup, 2),
                    ],
                }
            );
            Assert.Equal(NowBrowserMessageClass.Popup, encoded[32]);
            encoded[32] = NowBrowserMessageClass.Prompt;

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
                0x3A, 0x00, 0x00, 0x00, 0x22, 0x01, 0x01, 0x00, 0x07, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
                0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73,
                0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x0F, 0x05, 0x00, 0x00, 0x00, 0x01, 0x09, 0x06, 0x00, 0x00, 0x00, 0x01, 0x63, 0x00,
                0x00, 0x00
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
                0x28, 0x00, 0x00, 0x00, 0x22, 0x01, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x01, 0x74, 0x00, 0x0A, 0x05, 0x4E, 0x61, 0x6D, 0x65, 0x3F, 0x00, 0x01, 0x78, 0x00
            };

            var decodedRequest = NowTest.MessageRoundtrip(request, requestEncoded);
            Assert.Equal(request.Payload, decodedRequest.Payload);
            Assert.Equal(NowBrowserPromptKind.JsPrompt, decodedRequest.Kind);

            var response = new NowMsgBrowserPromptRsp(3, NowBrowserDecision.Allow, new NowBrowserPromptAnswer.Text("Ada"));

            var responseEncoded = new byte[]
            {
                0x15, 0x00, 0x00, 0x00, 0x22, 0x02, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x05, 0x03, 0x41, 0x64, 0x61, 0x00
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
                0x16, 0x00, 0x00, 0x00, 0x22, 0x02, 0x01, 0x00, 0x09, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x06, 0x01, 0x00, 0x00, 0x00, 0x01, 0x02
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
                0x10, 0x00, 0x00, 0x00, 0x22, 0x02, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00,
                0x07, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
            };

            var decoded = NowTest.MessageRoundtrip(response, encoded);

            Assert.False(decoded.IsSuccess);
            Assert.Equal(NowBrowserDecision.Dismiss, decoded.Decision);
            var exception = Assert.Throws<NowProtocolException>(() => decoded.ThrowIfError());
            Assert.Equal(NowProtocolErrorCode.NotImplemented, exception.NowProtocolError);
            Assert.Equal(NowBrowserPromptAnswer.None.Instance, decoded.Answer(NowBrowserPromptKind.Permission));
        }

        [Fact]
        public void ChooserAndAccountAnswers()
        {
            var answer = new NowBrowserPromptAnswer.Chooser([0x10, 0x20], 0x01);
            var response = new NowMsgBrowserPromptRsp(2, NowBrowserDecision.Allow, answer);

            var encoded = new byte[]
            {
                0x1A, 0x00, 0x00, 0x00, 0x22, 0x02, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x0A, 0x02, 0x10, 0x00, 0x00, 0x00, 0x20, 0x00, 0x00,
                0x00, 0x01
            };

            var decoded = NowTest.MessageRoundtrip(response, encoded);
            var chooser = Assert.IsType<NowBrowserPromptAnswer.Chooser>(decoded.Answer(NowBrowserPromptKind.Chooser));
            Assert.Equal([0x10u, 0x20u], chooser.Items);
            Assert.Equal(0x01, chooser.Flags);

            var account = new NowMsgBrowserPromptRsp(2, NowBrowserDecision.Allow, new NowBrowserPromptAnswer.Account("acct"));
            Assert.Equal(new NowBrowserPromptAnswer.Account("acct"), account.Answer(NowBrowserPromptKind.Identity));

            var empty = new NowMsgBrowserPromptRsp(2, NowBrowserDecision.Allow, NowBrowserPromptAnswer.None.Instance);
            Assert.Throws<NowDecodeException>(() => empty.Answer(NowBrowserPromptKind.Chooser));
            Assert.Throws<NowDecodeException>(() => empty.Answer(NowBrowserPromptKind.Identity));
        }

        [Fact]
        public void AnswersSkipWhatTheyDoNotKnow()
        {
            // Bytes after the JavaScript prompt's text, as a newer minor version may append.
            var payload = new byte[] { 0x01, (byte)'a', 0x00, 0xFF };

            Assert.Equal(
                new NowBrowserPromptAnswer.Text("a"),
                NowBrowserPromptAnswer.Deserialize(NowBrowserPromptKind.JsPrompt, NowBrowserDecision.Allow, payload)
            );
            // A payload where the kind defines none.
            Assert.Equal(
                NowBrowserPromptAnswer.None.Instance,
                NowBrowserPromptAnswer.Deserialize(NowBrowserPromptKind.JsPrompt, NowBrowserDecision.Deny, payload)
            );
            // A kind this library does not know keeps its payload.
            var other = Assert.IsType<NowBrowserPromptAnswer.Other>(
                NowBrowserPromptAnswer.Deserialize((NowBrowserPromptKind)0x0100, NowBrowserDecision.Allow, payload)
            );
            Assert.Equal(payload, other.Payload);
        }

        [Fact]
        public void PermissionScopeKeepsUnknownFlags()
        {
            var response = new NowMsgBrowserPromptRsp(
                1,
                NowBrowserDecision.Allow,
                new NowBrowserPromptAnswer.Permission((NowBrowserScope)0x8, [NowBrowserDecision.Allow])
            );

            var answer = Assert.IsType<NowBrowserPromptAnswer.Permission>(response.Answer(NowBrowserPromptKind.Permission));
            Assert.Equal((NowBrowserScope)0x8, answer.Scope);
        }

        [Fact]
        public void RequestPayloadIsLengthPrefixed()
        {
            // A newer minor version's field after the payload, and one appended inside it.
            var request = new NowMsgBrowserPromptReq(
                3,
                new NowBrowserContext(),
                NowBrowserOrigin.Empty,
                "",
                new NowBrowserPromptPayload.JsDialog(NowBrowserJsDialog.Alert, "m", "")
            );
            var encoded = Encode(request).ToList();
            var payloadLengthAt = encoded.Count - 6;
            Assert.Equal(5, encoded[payloadLengthAt]);
            encoded[payloadLengthAt] = 6;
            encoded.AddRange([0xEE, 0xFF]);
            encoded[0] += 2;

            var decoded = NowMessage.Read(new NowReadCursor(encoded.ToArray())).Deserialize<NowMsgBrowserPromptReq>();

            Assert.Equal(request.Payload, decoded.Payload);
        }

        [Fact]
        public void StringsWithANullCharacterAreRejected()
        {
            static NowMsgBrowserPromptReq Request(string title) => new(
                3,
                new NowBrowserContext(),
                NowBrowserOrigin.Empty,
                title,
                new NowBrowserPromptPayload.Other(NowBrowserPromptKind.AppInstall, [])
            );

            var encodeException = Assert.Throws<NowEncodeException>(() => Encode(Request("a\0b")));
            Assert.Equal(NowEncodeException.ErrorKind.StringContainsNull, encodeException.Kind);

            var encoded = Encode(Request("a?b"));
            var questionMark = Array.IndexOf(encoded, (byte)'?');

            var interiorNull = (byte[])encoded.Clone();
            interiorNull[questionMark] = 0;
            var exception = Assert.Throws<NowDecodeException>(
                () => NowMessage.Read(new NowReadCursor(interiorNull)).Deserialize<NowMsgBrowserPromptReq>()
            );
            Assert.Equal(NowDecodeException.ErrorKind.StringContainsNull, exception.Kind);

            // The title's terminator follows "b".
            var badTerminator = (byte[])encoded.Clone();
            badTerminator[questionMark + 2] = (byte)'!';
            exception = Assert.Throws<NowDecodeException>(
                () => NowMessage.Read(new NowReadCursor(badTerminator)).Deserialize<NowMsgBrowserPromptReq>()
            );
            Assert.Equal(NowDecodeException.ErrorKind.InvalidStringTerminator, exception.Kind);
        }

        [Fact]
        public void OpaqueAndEmptyOriginsIdentifyNoSite()
        {
            Assert.True(new NowBrowserOrigin("https://a.b", "a.b").IdentifiesSite);
            var opaque = new NowBrowserOrigin(NowBrowserOrigin.Opaque, "");
            Assert.True(opaque.IsOpaque);
            Assert.False(opaque.IdentifiesSite);
            Assert.False(NowBrowserOrigin.Empty.IdentifiesSite);
        }

        [Fact]
        public void FrameSizeCheckDoesNotWrap()
        {
            // A header announcing 0xFFFFFFF8 bytes, which would wrap to 0 when added to the header size.
            var bytes = new byte[] { 0xF8, 0xFF, 0xFF, 0xFF, 0x22, 0x03, 0x00, 0x00 };

            Assert.False(NowMessage.IsInputHasEnoughBytes(bytes));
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

        private static NowMsgBrowserTabState SampleTabState() => new(new NowBrowserContext(3, 7))
        {
            State = NowBrowserTabFlags.Active | NowBrowserTabFlags.CanGoBack,
            Index = 1,
            LoadProgress = 1000,
            Security = NowBrowserSecurity.Secure,
            Title = "T",
            Url = "a.b",
            Origin = new NowBrowserOrigin("https://a.b", "a.b"),
        };

        [Fact]
        public void TabState()
        {
            var encoded = new byte[]
            {
                0x41, 0x00, 0x00, 0x00, 0x21, 0x01, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x07, 0x00, 0x00, 0x00,
                0xFF, 0x01, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0xE8, 0x03, 0x00, 0x00, 0x64, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x01, 0x54, 0x00,
                0x03, 0x61, 0x2E, 0x62, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E,
                0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x00, 0x00
            };

            var decoded = NowTest.MessageRoundtrip(SampleTabState(), encoded);

            Assert.Equal("a.b", decoded.Url);
            Assert.Equal(NowBrowserTabFlags.Active | NowBrowserTabFlags.CanGoBack, decoded.State);
        }

        [Fact]
        public void TabClosed()
        {
            var msg = new NowMsgBrowserTabClosed(3);

            var encoded = new byte[] { 0x04, 0x00, 0x00, 0x00, 0x21, 0x02, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00 };

            Assert.Equal(msg, NowTest.MessageRoundtrip(msg, encoded));
        }

        [Fact]
        public void TabCommand()
        {
            var msg = new NowMsgBrowserTabCommand(3, NowBrowserTabCommand.Navigate)
            {
                Value = NowMsgBrowserTabCommand.DispositionForegroundTab,
                Text = "a.b",
            };

            var encoded = new byte[]
            {
                0x0F, 0x00, 0x00, 0x00, 0x21, 0x03, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00,
                0x00, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00
            };

            Assert.Equal(msg, NowTest.MessageRoundtrip(msg, encoded));
        }

        [Fact]
        public void CapsetNegotiationGrantsClientChromeOnlyWhenBothSidesSetIt()
        {
            var client = new NowMsgBrowserCapset("client").WithTabCaps(NowBrowserTabCaps.ClientChrome | NowBrowserTabCaps.State);
            var server = new NowMsgBrowserCapset("server").WithTabCaps(NowBrowserTabCaps.State);

            Assert.Equal(NowBrowserTabCaps.State, client.Negotiate(server).TabCaps);
            Assert.Equal(
                NowBrowserTabCaps.ClientChrome | NowBrowserTabCaps.State,
                client.Negotiate(server.WithTabCaps((NowBrowserTabCaps)0xFF)).TabCaps
            );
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

        [Fact]
        public void FindCommandCarriesItsFlagsInValue()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_COMMAND_MSG
            // command 0x0010, value 0x1 forward | 0x2 match case = 0x3, text "a".
            var msg = new NowMsgBrowserTabCommand(3, NowBrowserTabCommand.Find)
            {
                Value = NowMsgBrowserTabCommand.FindForward | NowMsgBrowserTabCommand.FindMatchCase,
                Text = "a",
            };

            var encoded = new byte[]
            {
                0x0D, 0x00, 0x00, 0x00, 0x21, 0x03, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x10, 0x00, 0x03, 0x00,
                0x00, 0x00, 0x01, 0x61, 0x00
            };

            Assert.Equal(msg, NowTest.MessageRoundtrip(msg, encoded));
            Assert.Equal(0x4u, NowMsgBrowserTabCommand.FindNext);
        }

        [Fact]
        public void TabStatusText()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_STATUS_TEXT_MSG
            // tabId 3, text "a.b".
            var msg = new NowMsgBrowserTabStatusText(3, "a.b");

            var encoded = new byte[]
            {
                0x09, 0x00, 0x00, 0x00, 0x21, 0x06, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x03, 0x61, 0x2E, 0x62,
                0x00
            };

            Assert.Equal(msg, NowTest.MessageRoundtrip(msg, encoded));
        }

        private static NowMsgBrowserTabFindResult SampleFindResult() =>
            new(3, 5, 2, new NowBrowserRect(-1, 20, 30, 40)) { IsFinal = true };

        [Fact]
        public void TabFindResult()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_FIND_RESULT_MSG
            // msgFlags FINAL; tabId 3, matches 5, activeOrdinal 2, activeRect x -1 (signed), y 20, 30 x 40.
            var encoded = new byte[]
            {
                0x1C, 0x00, 0x00, 0x00, 0x21, 0x07, 0x01, 0x00, 0x03, 0x00, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00,
                0x02, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x14, 0x00, 0x00, 0x00, 0x1E, 0x00, 0x00, 0x00,
                0x28, 0x00, 0x00, 0x00
            };

            var decoded = NowTest.MessageRoundtrip(SampleFindResult(), encoded);

            Assert.Equal(SampleFindResult(), decoded);
            Assert.True(decoded.IsFinal);
            Assert.Equal(-1, decoded.ActiveRect.X);
        }

        [Fact]
        public void TruncatedTabFindResultIsRejected()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_RECT
            // The rectangle is 16 bytes; one short of it cannot be decoded.
            var encoded = Encode(SampleFindResult());
            var truncated = encoded[..^1];
            truncated[0] -= 1;

            Assert.Throws<NowDecodeException>(
                () => NowMessage.Read(new NowReadCursor(truncated)).Deserialize<NowMsgBrowserTabFindResult>()
            );
        }

        [Fact]
        public void TabHistoryRequest()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_HISTORY_REQ_MSG
            // requestId 0x80000001 (client-allocated), tabId 3.
            var msg = new NowMsgBrowserTabHistoryReq(0x8000_0001, 3);

            var encoded = new byte[]
            {
                0x08, 0x00, 0x00, 0x00, 0x21, 0x08, 0x00, 0x00, 0x01, 0x00, 0x00, 0x80, 0x03, 0x00, 0x00, 0x00
            };

            Assert.Equal(msg, NowTest.MessageRoundtrip(msg, encoded));
        }

        private static NowMsgBrowserTabHistoryRsp SampleHistory() => new(
            0x8000_0001,
            1,
            [new NowBrowserHistoryEntry(0, "A", "a.b"), new NowBrowserHistoryEntry(9, "B", "c.d")]
        );

        [Fact]
        public void TabHistoryResponse()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_HISTORY_RSP_MSG
            // requestId, a 10-byte success NOW_STATUS, currentIndex 1, two entries of icon, title and URL.
            var encoded = new byte[]
            {
                0x2D, 0x00, 0x00, 0x00, 0x21, 0x09, 0x00, 0x00, 0x01, 0x00, 0x00, 0x80, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x02, 0x0C, 0x00, 0x00, 0x00, 0x00,
                0x01, 0x41, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x0C, 0x09, 0x00, 0x00, 0x00, 0x01, 0x42, 0x00,
                0x03, 0x63, 0x2E, 0x64, 0x00
            };

            var decoded = NowTest.MessageRoundtrip(SampleHistory(), encoded);

            Assert.True(decoded.IsSuccess);
            Assert.Equal(0x8000_0001u, decoded.RequestId);
            Assert.Equal(1u, decoded.CurrentIndex);
            Assert.Equal(SampleHistory().Entries, decoded.Entries);
            Assert.Equal(new NowBrowserHistoryEntry(9, "B", "c.d"), decoded.CurrentEntry);
        }

        [Fact]
        public void TabHistoryErrorResponseCarriesNoHistory()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_HISTORY_RSP_MSG
            // An error NOW_STATUS (NOW_CODE_NOT_FOUND, 0x0004), currentIndex 0, no entries.
            var response = NowMsgBrowserTabHistoryRsp.FromError(
                0x8000_0001,
                new NowProtocolException(NowProtocolErrorCode.NotFound)
            );

            var encoded = new byte[]
            {
                0x13, 0x00, 0x00, 0x00, 0x21, 0x09, 0x00, 0x00, 0x01, 0x00, 0x00, 0x80, 0x01, 0x00, 0x01, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
            };

            var decoded = NowTest.MessageRoundtrip(response, encoded);

            Assert.False(decoded.IsSuccess);
            var exception = Assert.Throws<NowProtocolException>(() => decoded.ThrowIfError());
            Assert.Equal(NowProtocolErrorCode.NotFound, exception.NowProtocolError);
            Assert.Empty(decoded.Entries);
            Assert.Null(decoded.CurrentEntry);

            // The receiver ignores the history of an error answer, so a non-zero index (at offset 22)
            // does not make it malformed.
            encoded[22] = 5;
            var ignored = NowMessage.Read(new NowReadCursor(encoded)).Deserialize<NowMsgBrowserTabHistoryRsp>();
            Assert.Equal(0u, ignored.CurrentIndex);
        }

        [Fact]
        public void TabHistoryCurrentIndexMustNameAnEntry()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_HISTORY_RSP_MSG
            // Empty history is allowed on success; non-empty history requires currentIndex < entries.Count.
            var empty = new NowMsgBrowserTabHistoryRsp(1, 0, []);
            Assert.True(empty.IsSuccess);
            Assert.Empty(empty.Entries);
            Assert.Null(empty.CurrentEntry);
            var decodedEmpty = NowMessage.Read(new NowReadCursor(Encode(empty))).Deserialize<NowMsgBrowserTabHistoryRsp>();
            Assert.Empty(decodedEmpty.Entries);
            Assert.Null(decodedEmpty.CurrentEntry);

            var entry = new NowBrowserHistoryEntry(0, "", "");
            Assert.Throws<ArgumentOutOfRangeException>(() => new NowMsgBrowserTabHistoryRsp(1, 2, [entry, entry]));

            // currentIndex is at offset 22, after the header, the request identifier and the status.
            var encoded = Encode(SampleHistory());
            Assert.Equal(1, encoded[22]);
            encoded[22] = 2;

            var exception = Assert.Throws<NowDecodeException>(
                () => NowMessage.Read(new NowReadCursor(encoded)).Deserialize<NowMsgBrowserTabHistoryRsp>()
            );
            Assert.Equal(NowDecodeException.ErrorKind.InvalidHistoryIndex, exception.Kind);
        }

        private static NowMsgBrowserDownloadState SampleDownloadState() =>
            new(0x10, "f.zip", new NowBrowserOrigin("https://a.b", "a.b"))
            {
                TabId = 3,
                State = NowBrowserDownloadState.Waiting,
                Danger = NowBrowserDownloadDanger.DangerousFileType,
                Received = 0x0102,
                DangerText = "!",
            };

        [Fact]
        public void DownloadState()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_DOWNLOAD_STATE_MSG
            // downloadId 0x10, tabId 3, state 5 (waiting), danger 1 (dangerous file type), received
            // 0x102, total unknown (all ones), streamId 0, fileName "f.zip", origin, dangerText "!".
            var encoded = new byte[]
            {
                0x3A, 0x00, 0x00, 0x00, 0x26, 0x01, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x05, 0x01, 0x02, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
                0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x05, 0x66, 0x2E, 0x7A, 0x69, 0x70, 0x00, 0x0B, 0x68, 0x74,
                0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x01,
                0x21, 0x00
            };

            var decoded = NowTest.MessageRoundtrip(SampleDownloadState(), encoded);

            Assert.Equal(SampleDownloadState(), decoded);
            Assert.Null(decoded.KnownTotal);
        }

        [Fact]
        public void DownloadTotalIsKnownUnlessAllOnes()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_DOWNLOAD_STATE_MSG
            Assert.Equal(0xFFFF_FFFF_FFFF_FFFEul, (SampleDownloadState() with { Total = 0xFFFF_FFFF_FFFF_FFFE }).KnownTotal);
            Assert.Equal(0ul, (SampleDownloadState() with { Total = 0 }).KnownTotal);
        }

        [Fact]
        public void DownloadActionAndRemoved()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_DOWNLOAD_ACTION_MSG
            // downloadId 0x10, action 5 (deliver).
            var action = new NowMsgBrowserDownloadAction(0x10, NowBrowserDownloadAction.Deliver);
            Assert.Equal(
                action,
                NowTest.MessageRoundtrip(action, [0x05, 0x00, 0x00, 0x00, 0x26, 0x02, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x05])
            );

            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_DOWNLOAD_REMOVED_MSG
            var removed = new NowMsgBrowserDownloadRemoved(0x10);
            Assert.Equal(
                removed,
                NowTest.MessageRoundtrip(removed, [0x04, 0x00, 0x00, 0x00, 0x26, 0x03, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00])
            );
        }

        [Fact]
        public void CapsetNegotiationDeliversDownloadsOnlyWithTransferPush()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Capability Dependencies
            var all = NowBrowserDownloadCaps.State | NowBrowserDownloadCaps.Deliver | NowBrowserDownloadCaps.Danger;
            var client = new NowMsgBrowserCapset("client")
                .WithDownloadCaps(all)
                .WithCapability(NowBrowserMessageClass.Transfer, 0x4);
            var server = new NowMsgBrowserCapset("server").WithDownloadCaps(all);

            Assert.Equal(NowBrowserDownloadCaps.State | NowBrowserDownloadCaps.Danger, client.Negotiate(server).DownloadCaps);

            var reply = client.Negotiate(server.WithCapability(NowBrowserMessageClass.Transfer, 0x4));
            Assert.Equal(all, reply.DownloadCaps);
            client.CheckReply(reply);
        }

        private static readonly NowBrowserContext SampleTabContext = new(3, 7);

        [Fact]
        public void TabIndicators()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_INDICATORS_MSG
            // context tab 3, document 7; inUse camera 0x1 | microphone 0x2 | captured by another page
            // 0x100; origin "https://a.b", displayed "a.b".
            var msg = new NowMsgBrowserTabIndicators(
                SampleTabContext,
                NowBrowserIndicators.Camera | NowBrowserIndicators.Microphone | NowBrowserIndicators.Captured,
                new NowBrowserOrigin("https://a.b", "a.b")
            );

            var encoded = new byte[]
            {
                0x1E, 0x00, 0x00, 0x00, 0x21, 0x04, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x07, 0x00, 0x00, 0x00,
                0x03, 0x01, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62,
                0x00, 0x03, 0x61, 0x2E, 0x62, 0x00
            };

            Assert.Equal(msg, NowTest.MessageRoundtrip(msg, encoded));
        }

        [Fact]
        public void TabIndicatorsDefineNineResources()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_INDICATORS_MSG
            var all = Enum.GetValues<NowBrowserIndicators>().Aggregate(0u, (bits, flag) => bits | (uint)flag);
            Assert.Equal(0x1FFu, all);
            Assert.Equal(0x4u, (uint)NowBrowserIndicators.ScreenCapture);
            Assert.Equal(0x10u, (uint)NowBrowserIndicators.Device);
            Assert.Equal(0x40u, (uint)NowBrowserIndicators.KeyboardLock);
        }

        [Fact]
        public void TabFullscreen()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_FULLSCREEN_MSG
            // msgFlags ENTERED 0x0001 | KEYBOARD_LOCK 0x0002; context tab 3, document 7; origin.
            var msg = new NowMsgBrowserTabFullscreen(
                SampleTabContext,
                NowBrowserFullscreenFlags.Entered | NowBrowserFullscreenFlags.KeyboardLock,
                new NowBrowserOrigin("https://a.b", "a.b")
            );

            var encoded = new byte[]
            {
                0x1A, 0x00, 0x00, 0x00, 0x21, 0x05, 0x03, 0x00, 0x03, 0x00, 0x00, 0x00, 0x07, 0x00, 0x00, 0x00,
                0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E,
                0x62, 0x00
            };

            Assert.Equal(msg, NowTest.MessageRoundtrip(msg, encoded));
        }

        [Fact]
        public void TabFullscreenExitClearsEntered()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_FULLSCREEN_MSG
            // ENTERED is clear on exit: msgFlags 0; an empty origin is two empty NOW_VARSTRs.
            var msg = new NowMsgBrowserTabFullscreen(SampleTabContext, NowBrowserFullscreenFlags.None, NowBrowserOrigin.Empty);

            var encoded = new byte[]
            {
                0x0C, 0x00, 0x00, 0x00, 0x21, 0x05, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x07, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00
            };

            Assert.Equal(msg, NowTest.MessageRoundtrip(msg, encoded));
        }

        [Fact]
        public void OmniboxQuery()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_OMNIBOX_QUERY_MSG
            // requestId 0x80000002 (client-allocated), tabId 3, cursor 2, text "ab".
            var msg = new NowMsgBrowserOmniboxQuery(0x8000_0002, 3, 2, "ab");

            var encoded = new byte[]
            {
                0x10, 0x00, 0x00, 0x00, 0x21, 0x0A, 0x00, 0x00, 0x02, 0x00, 0x00, 0x80, 0x03, 0x00, 0x00, 0x00,
                0x02, 0x00, 0x00, 0x00, 0x02, 0x61, 0x62, 0x00
            };

            Assert.Equal(msg, NowTest.MessageRoundtrip(msg, encoded));
        }

        private static NowMsgBrowserOmniboxResult SampleOmniboxResult() => new(
            0x8000_0002,
            ".b",
            [new NowBrowserOmniboxSuggestion(NowBrowserOmniboxKind.Search, 9, "ab", "S", "ab")]
        )
        {
            IsFinal = true,
        };

        [Fact]
        public void OmniboxResult()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_OMNIBOX_RESULT_MSG
            // msgFlags FINAL; requestId 0x80000002, inlineCompletion ".b", one suggestion: kind 3
            // (search), icon 9, contents "ab", description "S", navigateText "ab".
            var encoded = new byte[]
            {
                0x1A, 0x00, 0x00, 0x00, 0x21, 0x0B, 0x01, 0x00, 0x02, 0x00, 0x00, 0x80, 0x02, 0x2E, 0x62, 0x00,
                0x01, 0x10, 0x03, 0x09, 0x00, 0x00, 0x00, 0x02, 0x61, 0x62, 0x00, 0x01, 0x53, 0x00, 0x02, 0x61,
                0x62, 0x00
            };

            var decoded = NowTest.MessageRoundtrip(SampleOmniboxResult(), encoded);

            Assert.True(decoded.IsFinal);
            Assert.Equal(0x8000_0002u, decoded.RequestId);
            Assert.Equal(".b", decoded.InlineCompletion);
            Assert.Equal(SampleOmniboxResult().Suggestions, decoded.Suggestions);
        }

        [Fact]
        public void OmniboxResultKeepsUnknownKinds()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_OMNIBOX_RESULT_MSG
            // kind is at offset 18, after the header, requestId, inlineCompletion, the list count, and the record length.
            var encoded = Encode(SampleOmniboxResult());
            Assert.Equal(3, encoded[18]);
            encoded[18] = 0x42;

            var decoded = NowMessage.Read(new NowReadCursor(encoded)).Deserialize<NowMsgBrowserOmniboxResult>();
            Assert.Equal((NowBrowserOmniboxKind)0x42, decoded.Suggestions[0].Kind);
        }

        [Fact]
        public void TruncatedOmniboxResultIsRejected()
        {
            // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_OMNIBOX_RESULT_MSG
            // The list announces one suggestion; without its last byte it cannot be decoded.
            var encoded = Encode(SampleOmniboxResult());
            var truncated = encoded[..^1];
            truncated[0] -= 1;

            Assert.Throws<NowDecodeException>(
                () => NowMessage.Read(new NowReadCursor(truncated)).Deserialize<NowMsgBrowserOmniboxResult>()
            );
        }

        [Fact]
        public void PromptLeavePageReloadFlag()
        {
            var msg = new NowMsgBrowserPromptReq(
                7,
                new NowBrowserContext(1, 2),
                new NowBrowserOrigin("https://a.b", "a.b"),
                "Reload",
                new NowBrowserPromptPayload.JsDialog(NowBrowserJsDialog.LeavePage, "", "")
            )
            {
                Flags = NowBrowserPromptFlags.TabModal | NowBrowserPromptFlags.Reload,
            };

            byte[] encoded =
            [
                0x35, 0x00, 0x00, 0x00, 0x22, 0x01, 0x14, 0x00, 0x07, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
                0x02, 0x00, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73,
                0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x06, 0x52, 0x65, 0x6C, 0x6F, 0x61, 0x64, 0x00, 0x04, 0x00, 0x00, 0x00, 0x00
            ];

            var decoded = NowTest.MessageRoundtrip(msg, encoded);
            Assert.Equal(NowBrowserPromptFlags.TabModal | NowBrowserPromptFlags.Reload, decoded.Flags);
        }

        [Fact]
        public void SitePermissionsMessages()
        {
            var req = new NowMsgBrowserSitePermissionsReq(0x8000_0001, "https://a.b");
            byte[] reqBytes =
            [
                0x11, 0x00, 0x00, 0x00, 0x22, 0x07, 0x00, 0x00, 0x01, 0x00, 0x00, 0x80, 0x0B, 0x68, 0x74, 0x74,
                0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00
            ];
            Assert.Equal(req, NowTest.MessageRoundtrip(req, reqBytes));

            var rsp = new NowMsgBrowserSitePermissionsRsp(
                0x8000_0001,
                [
                    new NowBrowserSitePermissionEntry(
                        new NowBrowserOrigin("https://a.b", "a.b"),
                        NowBrowserPermission.Camera,
                        NowBrowserSitePermissionSetting.Allow,
                        NowBrowserSitePermissionFlags.Policy,
                        "Camera"
                    )
                ]
            );
            byte[] rspBytes =
            [
                0x2E, 0x00, 0x00, 0x00, 0x22, 0x08, 0x00, 0x00, 0x01, 0x00, 0x00, 0x80, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x1E, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F,
                0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x00, 0x01, 0x01, 0x06, 0x43,
                0x61, 0x6D, 0x65, 0x72, 0x61, 0x00
            ];
            var decodedRsp = NowTest.MessageRoundtrip(rsp, rspBytes);
            Assert.Equal(rsp.Entries, decodedRsp.Entries);

            var set = new NowMsgBrowserSitePermissionSet(
                "https://a.b",
                NowBrowserPermission.Camera,
                NowBrowserSitePermissionSetting.Block
            );
            byte[] setBytes =
            [
                0x10, 0x00, 0x00, 0x00, 0x22, 0x09, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F,
                0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x00, 0x02
            ];
            Assert.Equal(set, NowTest.MessageRoundtrip(set, setBytes));

            Assert.Throws<NowEncodeException>(() => Encode(new NowMsgBrowserSitePermissionSet("", NowBrowserPermission.Camera, NowBrowserSitePermissionSetting.Allow)));
            Assert.Throws<NowEncodeException>(() => Encode(new NowMsgBrowserSitePermissionSet(NowBrowserOrigin.Opaque, NowBrowserPermission.Camera, NowBrowserSitePermissionSetting.Allow)));
        }

        [Fact]
        public void PopupMessages()
        {
            var item = new NowBrowserPopupItem(
                10,
                0,
                NowBrowserPopupItemType.Command,
                NowBrowserPopupItemFlags.Enabled,
                0,
                "Copy",
                "",
                "Ctrl+C"
            );
            var show = new NowMsgBrowserPopupShow(
                1,
                new NowBrowserContext(3, 4),
                NowBrowserPopupKind.ContextMenu,
                NowBrowserPopupKeyboard.Capture,
                new NowBrowserRect(10, 20, 0, 0),
                [item]
            );
            byte[] showBytes =
            [
                0x46, 0x00, 0x00, 0x00, 0x23, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x01, 0x00, 0x0A, 0x00, 0x00, 0x00, 0x14, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x1E,
                0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x04, 0x43,
                0x6F, 0x70, 0x79, 0x00, 0x00, 0x00, 0x06, 0x43, 0x74, 0x72, 0x6C, 0x2B, 0x43, 0x00
            ];
            var decodedShow = NowTest.MessageRoundtrip(show, showBytes);
            Assert.Equal(show.Items, decodedShow.Items);

            var update = new NowMsgBrowserPopupUpdate(1, new NowBrowserRect(10, 20, 0, 0), 10, [item]);
            byte[] updateBytes =
            [
                0x38, 0x00, 0x00, 0x00, 0x23, 0x02, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x0A, 0x00, 0x00, 0x00,
                0x14, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0A, 0x00, 0x00, 0x00,
                0x01, 0x1E, 0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00,
                0x04, 0x43, 0x6F, 0x70, 0x79, 0x00, 0x00, 0x00, 0x06, 0x43, 0x74, 0x72, 0x6C, 0x2B, 0x43, 0x00
            ];
            Assert.Equal(update.Items, NowTest.MessageRoundtrip(update, updateBytes).Items);

            var hide = new NowMsgBrowserPopupHide(1);
            Assert.Equal(hide, NowTest.MessageRoundtrip(hide, [0x04, 0x00, 0x00, 0x00, 0x23, 0x03, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00]));

            var rsp = new NowMsgBrowserPopupRsp(1, [10]);
            Assert.Equal(rsp.Selected, NowTest.MessageRoundtrip(rsp, [0x09, 0x00, 0x00, 0x00, 0x23, 0x04, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x0A, 0x00, 0x00, 0x00]).Selected);

            var cancelled = new NowMsgBrowserPopupRsp(1, [], true);
            Assert.True(NowTest.MessageRoundtrip(cancelled, [0x05, 0x00, 0x00, 0x00, 0x23, 0x04, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00]).Cancelled);

            var ev = new NowMsgBrowserPopupEvent(1, NowBrowserPopupEventKind.Highlighted, 10);
            Assert.Equal(ev, NowTest.MessageRoundtrip(ev, [0x09, 0x00, 0x00, 0x00, 0x23, 0x05, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x0A, 0x00, 0x00, 0x00]));

            var tooltip = new NowMsgBrowserTooltip(3, new NowBrowserRect(5, 6, 7, 8), "Tip");
            byte[] tooltipBytes =
            [
                0x19, 0x00, 0x00, 0x00, 0x23, 0x06, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00,
                0x06, 0x00, 0x00, 0x00, 0x07, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00, 0x03, 0x54, 0x69, 0x70,
                0x00
            ];
            Assert.Equal(tooltip, NowTest.MessageRoundtrip(tooltip, tooltipBytes));
        }

        [Fact]
        public void TransferMessages()
        {
            var open = new NowMsgBrowserTransferOpen(
                1,
                NowBrowserTransferPurpose.Download,
                NowBrowserTransferAccess.Push,
                1024,
                "a.bin",
                "application/octet-stream"
            );
            byte[] openBytes =
            [
                0x2F, 0x00, 0x00, 0x00, 0x25, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x03, 0x04, 0x00, 0x04,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x05, 0x61, 0x2E, 0x62, 0x69, 0x6E, 0x00, 0x18, 0x61, 0x70,
                0x70, 0x6C, 0x69, 0x63, 0x61, 0x74, 0x69, 0x6F, 0x6E, 0x2F, 0x6F, 0x63, 0x74, 0x65, 0x74, 0x2D,
                0x73, 0x74, 0x72, 0x65, 0x61, 0x6D, 0x00
            ];
            Assert.Equal(open, NowTest.MessageRoundtrip(open, openBytes));

            var readReq = new NowMsgBrowserTransferReadReq(2, 1, 0, 4096);
            byte[] readReqBytes =
            [
                0x14, 0x00, 0x00, 0x00, 0x25, 0x02, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x10, 0x00, 0x00
            ];
            Assert.Equal(readReq, NowTest.MessageRoundtrip(readReq, readReqBytes));

            var readRsp = new NowMsgBrowserTransferReadRsp(2, [1, 2, 3], true);
            byte[] readRspBytes =
            [
                0x12, 0x00, 0x00, 0x00, 0x25, 0x03, 0x01, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0x01, 0x02, 0x03
            ];
            var decodedReadRsp = NowTest.MessageRoundtrip(readRsp, readRspBytes);
            Assert.True(decodedReadRsp.IsEof);
            Assert.Equal(readRsp.Data, decodedReadRsp.Data);

            var writeReq = new NowMsgBrowserTransferWriteReq(3, 1, 64, [4, 5], true);
            byte[] writeReqBytes =
            [
                0x13, 0x00, 0x00, 0x00, 0x25, 0x04, 0x01, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
                0x40, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x04, 0x05
            ];
            Assert.Equal(writeReq.Data, NowTest.MessageRoundtrip(writeReq, writeReqBytes).Data);

            var writeRsp = new NowMsgBrowserTransferWriteRsp(3);
            byte[] writeRspBytes =
            [
                0x0E, 0x00, 0x00, 0x00, 0x25, 0x05, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00
            ];
            Assert.True(NowTest.MessageRoundtrip(writeRsp, writeRspBytes).IsSuccess);

            var push = new NowMsgBrowserTransferPush(1, [6, 7], true);
            Assert.Equal(push.Data, NowTest.MessageRoundtrip(push, [0x07, 0x00, 0x00, 0x00, 0x25, 0x06, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x02, 0x06, 0x07]).Data);

            var credit = new NowMsgBrowserTransferCredit(1, 65_536);
            Assert.Equal(credit, NowTest.MessageRoundtrip(credit, [0x08, 0x00, 0x00, 0x00, 0x25, 0x07, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00]));

            var close = new NowMsgBrowserTransferClose(1, true);
            byte[] closeBytes =
            [
                0x0E, 0x00, 0x00, 0x00, 0x25, 0x08, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00
            ];
            Assert.True(NowTest.MessageRoundtrip(close, closeBytes).Commit);

            var imgPut = new NowMsgBrowserImagePut(9, 16, 16, 100, [0x89, 0x50, 0x4E, 0x47]);
            byte[] imgPutBytes =
            [
                0x11, 0x00, 0x00, 0x00, 0x25, 0x09, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00, 0x10, 0x00, 0x10, 0x00,
                0x64, 0x00, 0x00, 0x00, 0x04, 0x89, 0x50, 0x4E, 0x47
            ];
            Assert.Equal(imgPut.Data, NowTest.MessageRoundtrip(imgPut, imgPutBytes).Data);

            var imgDel = new NowMsgBrowserImageDelete(9);
            Assert.Equal(imgDel, NowTest.MessageRoundtrip(imgDel, [0x04, 0x00, 0x00, 0x00, 0x25, 0x0A, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00]));
        }

        [Fact]
        public void HandoffMessages()
        {
            var extReq = new NowMsgBrowserOpenExternalReq(
                1,
                new NowBrowserContext(3, 4),
                NowBrowserExternalKind.ExternalProtocol,
                new NowBrowserOrigin("https://a.b", "a.b"),
                "mailto:a@b",
                true
            );
            byte[] extReqBytes =
            [
                0x2B, 0x00, 0x00, 0x00, 0x28, 0x01, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x01, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E,
                0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x0A, 0x6D, 0x61, 0x69, 0x6C, 0x74, 0x6F, 0x3A, 0x61,
                0x40, 0x62, 0x00
            ];
            Assert.Equal(extReq, NowTest.MessageRoundtrip(extReq, extReqBytes));

            var extRsp = new NowMsgBrowserOpenExternalRsp(1, NowBrowserDecision.Allow);
            byte[] extRspBytes =
            [
                0x0F, 0x00, 0x00, 0x00, 0x28, 0x02, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01
            ];
            Assert.Equal(NowBrowserDecision.Allow, NowTest.MessageRoundtrip(extRsp, extRspBytes).Decision);

            var shareReq = new NowMsgBrowserShareReq(
                2,
                new NowBrowserContext(3, 4),
                new NowBrowserOrigin("https://a.b", "a.b"),
                "T",
                "B",
                "https://a.b",
                [5]
            );
            byte[] shareReqBytes =
            [
                0x36, 0x00, 0x00, 0x00, 0x28, 0x03, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62,
                0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x01, 0x54, 0x00, 0x01, 0x42, 0x00, 0x0B, 0x68, 0x74, 0x74,
                0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00, 0x01, 0x05, 0x00, 0x00, 0x00
            ];
            Assert.Equal(shareReq.Files, NowTest.MessageRoundtrip(shareReq, shareReqBytes).Files);

            var shareRsp = new NowMsgBrowserShareRsp(2, NowBrowserDecision.Dismiss);
            byte[] shareRspBytes =
            [
                0x0F, 0x00, 0x00, 0x00, 0x28, 0x04, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
            ];
            Assert.Equal(NowBrowserDecision.Dismiss, NowTest.MessageRoundtrip(shareRsp, shareRspBytes).Decision);

            var openUrl = new NowMsgBrowserOpenUrl(1, "https://a.b");
            byte[] openUrlBytes =
            [
                0x0E, 0x00, 0x00, 0x00, 0x28, 0x05, 0x00, 0x00, 0x01, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A,
                0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00
            ];
            Assert.Equal(openUrl, NowTest.MessageRoundtrip(openUrl, openUrlBytes));
        }

        [Fact]
        public void EnvMessages()
        {
            var envUpdate = new NowMsgBrowserEnvUpdate(
                [
                    new NowBrowserEnvProperty(NowBrowserEnvPropertyId.ColorScheme, [1]),
                    new NowBrowserEnvProperty(NowBrowserEnvPropertyId.ContentLanguages, [0x08, 0x66, 0x72, 0x2D, 0x43, 0x41, 0x2C, 0x65, 0x6E, 0x00]),
                ]
            );
            byte[] envUpdateBytes =
            [
                0x12, 0x00, 0x00, 0x00, 0x2A, 0x01, 0x00, 0x00, 0x02, 0x01, 0x00, 0x01, 0x01, 0x07, 0x00, 0x0A,
                0x08, 0x66, 0x72, 0x2D, 0x43, 0x41, 0x2C, 0x65, 0x6E, 0x00
            ];
            var decodedEnv = NowTest.MessageRoundtrip(envUpdate, envUpdateBytes);
            Assert.Equal(2, decodedEnv.Properties.Count);
            Assert.Equal(envUpdate.Properties[1].Value, decodedEnv.Properties[1].Value);

            var start = new NowMsgBrowserSensorStart(NowBrowserSensorKind.AmbientLight, 10);
            Assert.Equal(start, NowTest.MessageRoundtrip(start, [0x05, 0x00, 0x00, 0x00, 0x2A, 0x02, 0x00, 0x00, 0x08, 0x0A, 0x00, 0x00, 0x00]));

            var stop = new NowMsgBrowserSensorStop(NowBrowserSensorKind.AmbientLight);
            Assert.Equal(stop, NowTest.MessageRoundtrip(stop, [0x01, 0x00, 0x00, 0x00, 0x2A, 0x03, 0x00, 0x00, 0x08]));

            var data = new NowMsgBrowserSensorData(NowBrowserSensorKind.AmbientLight, 1_700_000_000_000, [42.5]);
            byte[] dataBytes =
            [
                0x12, 0x00, 0x00, 0x00, 0x2A, 0x04, 0x00, 0x00, 0x08, 0x00, 0x68, 0xE5, 0xCF, 0x8B, 0x01, 0x00,
                0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x40, 0x45, 0x40
            ];
            Assert.Equal(data.Values, NowTest.MessageRoundtrip(data, dataBytes).Values);

            Assert.Throws<NowEncodeException>(() => Encode(new NowMsgBrowserSensorData(NowBrowserSensorKind.AmbientLight, 0, [double.NaN])));
            Assert.Throws<NowEncodeException>(() => Encode(new NowMsgBrowserSensorStart(NowBrowserSensorKind.AmbientLight, 61)));
        }

        [Fact]
        public void PickerMessages()
        {
            var ctx = new NowBrowserContext(3, 4);
            var origin = new NowBrowserOrigin("https://a.b", "a.b");

            var colorReq = new NowMsgBrowserPickerReq(
                1,
                ctx,
                new NowBrowserRect(10, 20, 30, 40),
                origin,
                new NowBrowserPickerReqPayload.Color(0x1122_33FF, [0xFF00_00FF])
            );
            byte[] colorReqBytes =
            [
                0x39, 0x00, 0x00, 0x00, 0x24, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x01, 0x0A, 0x00, 0x00, 0x00, 0x14, 0x00, 0x00, 0x00, 0x1E, 0x00, 0x00,
                0x00, 0x28, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E,
                0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x09, 0xFF, 0x33, 0x22, 0x11, 0x01, 0xFF, 0x00, 0x00,
                0xFF
            ];
            var decodedColor = NowTest.MessageRoundtrip(colorReq, colorReqBytes);
            var colorPayload = Assert.IsType<NowBrowserPickerReqPayload.Color>(decodedColor.Payload);
            Assert.Equal(0x1122_33FFu, colorPayload.Current);
            Assert.Equal([0xFF00_00FFu], colorPayload.Suggested);

            var fileReq = new NowMsgBrowserPickerReq(
                2,
                ctx,
                default,
                origin,
                new NowBrowserPickerReqPayload.FileOpen(
                    new NowBrowserFileRequest(
                        NowBrowserFileRequestFlags.Multiple | NowBrowserFileRequestFlags.DeliverStream,
                        NowBrowserStartIn.Documents,
                        [new NowBrowserFileFilter("Images", ".png")],
                        "",
                        "Open"
                    )
                )
            );
            byte[] fileReqBytes =
            [
                0x4A, 0x00, 0x00, 0x00, 0x24, 0x01, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E,
                0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x1A, 0x09, 0x01, 0x01, 0x0E, 0x06, 0x49, 0x6D, 0x61,
                0x67, 0x65, 0x73, 0x00, 0x04, 0x2E, 0x70, 0x6E, 0x67, 0x00, 0x00, 0x00, 0x04, 0x4F, 0x70, 0x65,
                0x6E, 0x00
            ];
            var decodedFileReq = NowTest.MessageRoundtrip(fileReq, fileReqBytes);
            var openPayload = Assert.IsType<NowBrowserPickerReqPayload.FileOpen>(decodedFileReq.Payload);
            Assert.Equal("Open", openPayload.Request.Title);

            var picked = new NowBrowserPickedFile(
                NowBrowserFileDelivery.Stream,
                NowBrowserPickedFileFlags.None,
                128,
                1_700_000_000_000,
                0x8000_0001,
                0,
                "a.png",
                "dir/a.png",
                "image/png",
                ""
            );
            var rsp = new NowMsgBrowserPickerRsp(2, NowBrowserDecision.Allow, new NowBrowserPickerAnswer.Files([picked]));
            byte[] rspBytes =
            [
                0x4B, 0x00, 0x00, 0x00, 0x24, 0x02, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x3B, 0x01, 0x39, 0x01, 0x00, 0x80, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x68, 0xE5, 0xCF, 0x8B, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x80,
                0x00, 0x00, 0x00, 0x00, 0x05, 0x61, 0x2E, 0x70, 0x6E, 0x67, 0x00, 0x09, 0x64, 0x69, 0x72, 0x2F,
                0x61, 0x2E, 0x70, 0x6E, 0x67, 0x00, 0x09, 0x69, 0x6D, 0x61, 0x67, 0x65, 0x2F, 0x70, 0x6E, 0x67,
                0x00, 0x00, 0x00
            ];
            var decodedRsp = NowTest.MessageRoundtrip(rsp, rspBytes);
            var filesAnswer = Assert.IsType<NowBrowserPickerAnswer.Files>(decodedRsp.Answer(NowBrowserPickerKind.FileOpen));
            Assert.Equal([picked], filesAnswer.Entries);

            var filesMsg = new NowMsgBrowserPickerFiles(2, [picked]);
            byte[] filesBytes =
            [
                0x3F, 0x00, 0x00, 0x00, 0x24, 0x04, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x01, 0x39, 0x01, 0x00,
                0x80, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x68, 0xE5, 0xCF, 0x8B, 0x01, 0x00, 0x00,
                0x01, 0x00, 0x00, 0x80, 0x00, 0x00, 0x00, 0x00, 0x05, 0x61, 0x2E, 0x70, 0x6E, 0x67, 0x00, 0x09,
                0x64, 0x69, 0x72, 0x2F, 0x61, 0x2E, 0x70, 0x6E, 0x67, 0x00, 0x09, 0x69, 0x6D, 0x61, 0x67, 0x65,
                0x2F, 0x70, 0x6E, 0x67, 0x00, 0x00, 0x00
            ];
            Assert.Equal([picked], NowTest.MessageRoundtrip(filesMsg, filesBytes).Files);

            var cancel = new NowMsgBrowserPickerCancel(2, NowBrowserCancelReason.Navigation);
            Assert.Equal(cancel, NowTest.MessageRoundtrip(cancel, [0x05, 0x00, 0x00, 0x00, 0x24, 0x03, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x01]));

            var bad = picked with { RelativePath = "../escape" };
            Assert.Throws<NowEncodeException>(() => Encode(new NowMsgBrowserPickerFiles(1, [bad])));
        }

        [Fact]
        public void NotificationMessages()
        {
            var id = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
            var show = new NowMsgBrowserNotificationShow(
                id,
                3,
                new NowBrowserOrigin("https://a.b", "a.b"),
                "Hi",
                "Msg",
                NowBrowserNotificationFlags.RequireInteraction | NowBrowserNotificationFlags.Silent,
                1_700_000_000_000,
                5,
                0,
                0,
                "en",
                [
                    new NowBrowserNotificationAction(NowBrowserNotificationActionKind.Button, 0, "Open"),
                    new NowBrowserNotificationAction(NowBrowserNotificationActionKind.TextReply, 0, "Reply", "Type..."),
                ]
            );
            byte[] showBytes =
            [
                0x82, 0x00, 0x00, 0x00, 0x27, 0x01, 0x03, 0x00, 0x24, 0x30, 0x30, 0x31, 0x31, 0x32, 0x32, 0x33,
                0x33, 0x2D, 0x34, 0x34, 0x35, 0x35, 0x2D, 0x36, 0x36, 0x37, 0x37, 0x2D, 0x38, 0x38, 0x39, 0x39,
                0x2D, 0x61, 0x61, 0x62, 0x62, 0x63, 0x63, 0x64, 0x64, 0x65, 0x65, 0x66, 0x66, 0x00, 0x03, 0x00,
                0x00, 0x00, 0x00, 0x68, 0xE5, 0xCF, 0x8B, 0x01, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61,
                0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x02, 0x48, 0x69, 0x00, 0x03, 0x4D, 0x73, 0x67,
                0x00, 0x02, 0x65, 0x6E, 0x00, 0x02, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x04, 0x4F, 0x70, 0x65,
                0x6E, 0x00, 0x00, 0x00, 0x15, 0x01, 0x00, 0x00, 0x00, 0x00, 0x05, 0x52, 0x65, 0x70, 0x6C, 0x79,
                0x00, 0x07, 0x54, 0x79, 0x70, 0x65, 0x2E, 0x2E, 0x2E, 0x00
            ];
            var decodedShow = NowTest.MessageRoundtrip(show, showBytes);
            Assert.Equal(show.ActionList, decodedShow.ActionList);

            var close = new NowMsgBrowserNotificationClose(id);
            byte[] closeBytes =
            [
                0x26, 0x00, 0x00, 0x00, 0x27, 0x02, 0x00, 0x00, 0x24, 0x30, 0x30, 0x31, 0x31, 0x32, 0x32, 0x33,
                0x33, 0x2D, 0x34, 0x34, 0x35, 0x35, 0x2D, 0x36, 0x36, 0x37, 0x37, 0x2D, 0x38, 0x38, 0x39, 0x39,
                0x2D, 0x61, 0x61, 0x62, 0x62, 0x63, 0x63, 0x64, 0x64, 0x65, 0x65, 0x66, 0x66, 0x00
            ];
            Assert.Equal(close, NowTest.MessageRoundtrip(close, closeBytes));

            var ev = new NowMsgBrowserNotificationEvent(id, NowBrowserNotificationEventKind.ReplySent, 1, "OK");
            byte[] evBytes =
            [
                0x2C, 0x00, 0x00, 0x00, 0x27, 0x03, 0x00, 0x00, 0x24, 0x30, 0x30, 0x31, 0x31, 0x32, 0x32, 0x33,
                0x33, 0x2D, 0x34, 0x34, 0x35, 0x35, 0x2D, 0x36, 0x36, 0x37, 0x37, 0x2D, 0x38, 0x38, 0x39, 0x39,
                0x2D, 0x61, 0x61, 0x62, 0x62, 0x63, 0x63, 0x64, 0x64, 0x65, 0x65, 0x66, 0x66, 0x00, 0x03, 0x01,
                0x02, 0x4F, 0x4B, 0x00
            ];
            Assert.Equal(ev, NowTest.MessageRoundtrip(ev, evBytes));
        }

        [Fact]
        public void MediaMessages()
        {
            var session = new NowMsgBrowserMediaSession(
                3,
                NowBrowserPlaybackState.Playing,
                NowBrowserMediaActionMask.Play | NowBrowserMediaActionMask.Pause | NowBrowserMediaActionMask.SeekTo,
                180_000,
                30_000,
                1.5,
                9,
                "Song",
                "Art",
                "Alb"
            );
            byte[] sessionBytes =
            [
                0x35, 0x00, 0x00, 0x00, 0x29, 0x01, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x02, 0x83, 0x00, 0x00,
                0x00, 0x20, 0xBF, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x30, 0x75, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xF8, 0x3F, 0x09, 0x00, 0x00, 0x00, 0x04, 0x53, 0x6F,
                0x6E, 0x67, 0x00, 0x03, 0x41, 0x72, 0x74, 0x00, 0x03, 0x41, 0x6C, 0x62, 0x00
            ];
            Assert.Equal(session, NowTest.MessageRoundtrip(session, sessionBytes));

            var cleared = new NowMsgBrowserMediaCleared(3);
            Assert.Equal(cleared, NowTest.MessageRoundtrip(cleared, [0x04, 0x00, 0x00, 0x00, 0x29, 0x02, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00]));

            var action = new NowMsgBrowserMediaAction(3, NowBrowserMediaAction.SeekTo, 45_000);
            byte[] actionBytes =
            [
                0x0D, 0x00, 0x00, 0x00, 0x29, 0x03, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x07, 0xC8, 0xAF, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00
            ];
            Assert.Equal(action, NowTest.MessageRoundtrip(action, actionBytes));
        }

        [Fact]
        public void TextInputMessages()
        {
            var ctx = new NowBrowserContext(3, 4);
            var state = new NowMsgBrowserTextState(
                ctx,
                NowBrowserTextFlags.Focused | NowBrowserTextFlags.ShowKeyboard,
                7,
                NowBrowserInputType.Email,
                NowBrowserInputMode.Email,
                NowBrowserEnterKeyHint.Send,
                NowBrowserAutocapitalize.None,
                new NowBrowserRect(10, 20, 2, 16),
                new NowBrowserRect(8, 18, 200, 24),
                1,
                3,
                "a@b"
            );
            byte[] stateBytes =
            [
                0x3D, 0x00, 0x00, 0x00, 0x2B, 0x01, 0x21, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00,
                0x07, 0x00, 0x00, 0x00, 0x02, 0x07, 0x07, 0x01, 0x0A, 0x00, 0x00, 0x00, 0x14, 0x00, 0x00, 0x00,
                0x02, 0x00, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00, 0x12, 0x00, 0x00, 0x00,
                0xC8, 0x00, 0x00, 0x00, 0x18, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x03, 0x61, 0x40, 0x62, 0x00
            ];
            Assert.Equal(state, NowTest.MessageRoundtrip(state, stateBytes));

            var comp = new NowMsgBrowserTextComposition(
                ctx,
                7,
                2,
                "ni",
                [new NowBrowserCompositionSpan(0, 2, NowBrowserUnderlineStyle.Thick)]
            );
            byte[] compBytes =
            [
                0x1F, 0x00, 0x00, 0x00, 0x2B, 0x02, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00,
                0x07, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x02, 0x6E, 0x69, 0x00, 0x01, 0x09, 0x00, 0x00,
                0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x01
            ];
            Assert.Equal(comp.Spans, NowTest.MessageRoundtrip(comp, compBytes).Spans);

            var commit = new NowMsgBrowserTextCommit(ctx, 7, "ok");
            byte[] commitBytes =
            [
                0x10, 0x00, 0x00, 0x00, 0x2B, 0x03, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00,
                0x07, 0x00, 0x00, 0x00, 0x02, 0x6F, 0x6B, 0x00
            ];
            Assert.Equal(commit, NowTest.MessageRoundtrip(commit, commitBytes));
        }

        [Fact]
        public void CredentialMessages()
        {
            var ctx = new NowBrowserContext(3, 4);
            var origin = new NowBrowserOrigin("https://a.b", "a.b");

            var form = new NowMsgBrowserCredForm(
                1,
                ctx,
                NowBrowserCredFormKind.SignIn,
                10,
                origin,
                [
                    new NowBrowserCredField(10, NowBrowserCredFieldType.Username, "User"),
                    new NowBrowserCredField(11, NowBrowserCredFieldType.CurrentPassword, "Pass"),
                ],
                NowBrowserCredFormFlags.NotSecure
            );
            byte[] formBytes =
            [
                0x42, 0x00, 0x00, 0x00, 0x2C, 0x01, 0x02, 0x00, 0x01, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x01, 0x0A, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A,
                0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02,
                0x0C, 0x0A, 0x00, 0x00, 0x00, 0x01, 0x00, 0x04, 0x55, 0x73, 0x65, 0x72, 0x00, 0x0C, 0x0B, 0x00,
                0x00, 0x00, 0x03, 0x00, 0x04, 0x50, 0x61, 0x73, 0x73, 0x00
            ];
            Assert.Equal(form.Fields, NowTest.MessageRoundtrip(form, formBytes).Fields);

            var suggestions = new NowMsgBrowserCredSuggestions(1, ctx, [new NowBrowserCredSuggestion("c1", "ada", "Vault")]);
            byte[] suggestionsBytes =
            [
                0x22, 0x00, 0x00, 0x00, 0x2C, 0x02, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x01, 0x14, 0x02, 0x63, 0x31, 0x00, 0x03, 0x61, 0x64, 0x61, 0x00, 0x05,
                0x56, 0x61, 0x75, 0x6C, 0x74, 0x00, 0x00, 0x00, 0x00, 0x00
            ];
            Assert.Equal(suggestions.Suggestions, NowTest.MessageRoundtrip(suggestions, suggestionsBytes).Suggestions);

            var fillReq = new NowMsgBrowserCredFillReq(2, 1, ctx, "c1", [10, 11]);
            byte[] fillReqBytes =
            [
                0x1D, 0x00, 0x00, 0x00, 0x2C, 0x03, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
                0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x02, 0x63, 0x31, 0x00, 0x02, 0x0A, 0x00, 0x00,
                0x00, 0x0B, 0x00, 0x00, 0x00
            ];
            Assert.Equal(fillReq.FieldIds, NowTest.MessageRoundtrip(fillReq, fillReqBytes).FieldIds);

            var fillRsp = new NowMsgBrowserCredFillRsp(
                2,
                [new NowBrowserCredFieldValue(10, "ada"), new NowBrowserCredFieldValue(11, "secret-value")]
            );
            byte[] fillRspBytes =
            [
                0x2C, 0x00, 0x00, 0x00, 0x2C, 0x04, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x09, 0x0A, 0x00, 0x00, 0x00, 0x03, 0x61, 0x64, 0x61,
                0x00, 0x12, 0x0B, 0x00, 0x00, 0x00, 0x0C, 0x73, 0x65, 0x63, 0x72, 0x65, 0x74, 0x2D, 0x76, 0x61,
                0x6C, 0x75, 0x65, 0x00
            ];
            Assert.DoesNotContain("secret-value", fillRsp.ToString());
            Assert.DoesNotContain("secret-value", fillRsp.Values[1].ToString());
            Assert.Equal(fillRsp.Values, NowTest.MessageRoundtrip(fillRsp, fillRspBytes).Values);

            var saveReq = new NowMsgBrowserCredSaveReq(3, ctx, origin, "ada", "new-secret", true, "ada-old");
            byte[] saveReqBytes =
            [
                0x38, 0x00, 0x00, 0x00, 0x2C, 0x05, 0x01, 0x00, 0x03, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62,
                0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x64, 0x61, 0x00, 0x0A, 0x6E, 0x65, 0x77, 0x2D,
                0x73, 0x65, 0x63, 0x72, 0x65, 0x74, 0x00, 0x07, 0x61, 0x64, 0x61, 0x2D, 0x6F, 0x6C, 0x64, 0x00
            ];
            Assert.DoesNotContain("new-secret", saveReq.ToString());
            Assert.Equal(saveReq, NowTest.MessageRoundtrip(saveReq, saveReqBytes));

            var saveRsp = new NowMsgBrowserCredSaveRsp(3, NowBrowserDecision.Deny, true);
            byte[] saveRspBytes =
            [
                0x0F, 0x00, 0x00, 0x00, 0x2C, 0x06, 0x01, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02
            ];
            var decodedSaveRsp = NowTest.MessageRoundtrip(saveRsp, saveRspBytes);
            Assert.True(decodedSaveRsp.Never);
            Assert.Equal(NowBrowserDecision.Deny, decodedSaveRsp.Decision);

            var certSelectReq = new NowMsgBrowserCertSelectReq(4, ctx, origin, "a.b:443", [[0x30, 0x00]], [0x0403, 0x0804]);
            byte[] certSelectReqBytes =
            [
                0x30, 0x00, 0x00, 0x00, 0x2C, 0x07, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62,
                0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x07, 0x61, 0x2E, 0x62, 0x3A, 0x34, 0x34, 0x33, 0x00, 0x01,
                0x02, 0x30, 0x00, 0x02, 0x03, 0x04, 0x04, 0x08
            ];
            var decodedCertSelectReq = NowTest.MessageRoundtrip(certSelectReq, certSelectReqBytes);
            Assert.Equal(certSelectReq.Algorithms, decodedCertSelectReq.Algorithms);
            Assert.Equal(certSelectReq.Authorities[0], decodedCertSelectReq.Authorities[0]);

            var certSelectRsp = new NowMsgBrowserCertSelectRsp(4, NowBrowserDecision.Allow, 0x8000_0005, [[0x30, 0x02, 0x05, 0x00]], [0x0403]);
            byte[] certSelectRspBytes =
            [
                0x1C, 0x00, 0x00, 0x00, 0x2C, 0x08, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x05, 0x00, 0x00, 0x80, 0x01, 0x04, 0x30, 0x02, 0x05,
                0x00, 0x01, 0x03, 0x04
            ];
            var decodedCertSelectRsp = NowTest.MessageRoundtrip(certSelectRsp, certSelectRspBytes);
            Assert.Equal(0x8000_0005u, decodedCertSelectRsp.KeyId);
            Assert.Equal(certSelectRsp.Chain[0], decodedCertSelectRsp.Chain[0]);

            var certSignReq = new NowMsgBrowserCertSignReq(5, 0x8000_0005, 0x0403, [0xDE, 0xAD]);
            byte[] certSignReqBytes =
            [
                0x0D, 0x00, 0x00, 0x00, 0x2C, 0x09, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00, 0x05, 0x00, 0x00, 0x80,
                0x03, 0x04, 0x02, 0xDE, 0xAD
            ];
            Assert.Equal(certSignReq.Input, NowTest.MessageRoundtrip(certSignReq, certSignReqBytes).Input);

            var certSignRsp = new NowMsgBrowserCertSignRsp(5, [0xBE, 0xEF]);
            byte[] certSignRspBytes =
            [
                0x11, 0x00, 0x00, 0x00, 0x2C, 0x0A, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0xBE, 0xEF
            ];
            Assert.Equal(certSignRsp.Signature, NowTest.MessageRoundtrip(certSignRsp, certSignRspBytes).Signature);

            var certRelease = new NowMsgBrowserCertRelease(0x8000_0005);
            Assert.Equal(certRelease, NowTest.MessageRoundtrip(certRelease, [0x04, 0x00, 0x00, 0x00, 0x2C, 0x0B, 0x00, 0x00, 0x05, 0x00, 0x00, 0x80]));
        }

        [Fact]
        public void PromptChooserIdentityAppInstallAndChooserMessages()
        {
            var ctx = new NowBrowserContext(3, 4);
            var origin = new NowBrowserOrigin("https://a.b", "a.b");

            var chooserReq = new NowMsgBrowserPromptReq(
                10,
                ctx,
                origin,
                "Pick",
                new NowBrowserPromptPayload.Chooser(
                    NowBrowserChooserKind.Capture,
                    NowBrowserChooserFlags.Rescan | NowBrowserChooserFlags.Audio,
                    "Share"
                )
            );
            byte[] chooserReqBytes =
            [
                0x38, 0x00, 0x00, 0x00, 0x22, 0x01, 0x00, 0x00, 0x0A, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73,
                0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x04, 0x50, 0x69, 0x63, 0x6B, 0x00, 0x09, 0x05, 0x06, 0x05, 0x53, 0x68, 0x61, 0x72, 0x65, 0x00
            ];
            Assert.Equal(chooserReq.Payload, NowTest.MessageRoundtrip(chooserReq, chooserReqBytes).Payload);

            var idpReq = new NowMsgBrowserPromptReq(
                11,
                ctx,
                origin,
                "Sign in",
                new NowBrowserPromptPayload.Identity(
                    new NowBrowserOrigin("https://idp.test", "idp.test"),
                    [new NowBrowserIdentityAccount("acc1", "Ada", "ada@idp.test", 5, NowBrowserIdentityAccountFlags.Returning)]
                )
            );
            byte[] idpReqBytes =
            [
                0x6E, 0x00, 0x00, 0x00, 0x22, 0x01, 0x00, 0x00, 0x0B, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73,
                0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x07, 0x53, 0x69, 0x67, 0x6E, 0x20, 0x69, 0x6E, 0x00, 0x3C, 0x10, 0x68, 0x74, 0x74, 0x70, 0x73,
                0x3A, 0x2F, 0x2F, 0x69, 0x64, 0x70, 0x2E, 0x74, 0x65, 0x73, 0x74, 0x00, 0x08, 0x69, 0x64, 0x70,
                0x2E, 0x74, 0x65, 0x73, 0x74, 0x00, 0x01, 0x1E, 0x04, 0x61, 0x63, 0x63, 0x31, 0x00, 0x03, 0x41,
                0x64, 0x61, 0x00, 0x0C, 0x61, 0x64, 0x61, 0x40, 0x69, 0x64, 0x70, 0x2E, 0x74, 0x65, 0x73, 0x74,
                0x00, 0x05, 0x00, 0x00, 0x00, 0x01
            ];
            var decodedIdp = Assert.IsType<NowBrowserPromptPayload.Identity>(NowTest.MessageRoundtrip(idpReq, idpReqBytes).Payload);
            Assert.Equal("acc1", decodedIdp.Accounts[0].AccountId);

            var appReq = new NowMsgBrowserPromptReq(
                12,
                ctx,
                origin,
                "Install",
                new NowBrowserPromptPayload.AppInstall("App", "https://a.b/", 6)
            );
            byte[] appReqBytes =
            [
                0x49, 0x00, 0x00, 0x00, 0x22, 0x01, 0x00, 0x00, 0x0C, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
                0x04, 0x00, 0x00, 0x00, 0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73,
                0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x07, 0x49, 0x6E, 0x73, 0x74, 0x61, 0x6C, 0x6C, 0x00, 0x17, 0x03, 0x41, 0x70, 0x70, 0x00, 0x0C,
                0x68, 0x74, 0x74, 0x70, 0x73, 0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x2F, 0x00, 0x06, 0x00, 0x00,
                0x00
            ];
            Assert.Equal(appReq.Payload, NowTest.MessageRoundtrip(appReq, appReqBytes).Payload);

            var itemsMsg = new NowMsgBrowserChooserItems(
                10,
                [
                    new NowBrowserChooserItem(1, NowBrowserChooserItemOp.Upsert, NowBrowserChooserItemFlags.Screen, 0xFF, 8, "Screen 1", "1920x1080"),
                    new NowBrowserChooserItem(2, NowBrowserChooserItemOp.Remove),
                ],
                true
            );
            byte[] itemsBytes =
            [
                0x36, 0x00, 0x00, 0x00, 0x22, 0x04, 0x01, 0x00, 0x0A, 0x00, 0x00, 0x00, 0x02, 0x20, 0x01, 0x00,
                0x00, 0x00, 0x00, 0x08, 0xFF, 0x08, 0x00, 0x00, 0x00, 0x08, 0x53, 0x63, 0x72, 0x65, 0x65, 0x6E,
                0x20, 0x31, 0x00, 0x09, 0x31, 0x39, 0x32, 0x30, 0x78, 0x31, 0x30, 0x38, 0x30, 0x00, 0x0F, 0x02,
                0x00, 0x00, 0x00, 0x01, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
            ];
            Assert.Equal(itemsMsg.Items, NowTest.MessageRoundtrip(itemsMsg, itemsBytes).Items);

            var stateMsg = new NowMsgBrowserChooserState(10, NowBrowserChooserState.Scanning, "Searching");
            byte[] stateBytes =
            [
                0x10, 0x00, 0x00, 0x00, 0x22, 0x05, 0x00, 0x00, 0x0A, 0x00, 0x00, 0x00, 0x01, 0x09, 0x53, 0x65,
                0x61, 0x72, 0x63, 0x68, 0x69, 0x6E, 0x67, 0x00
            ];
            Assert.Equal(stateMsg, NowTest.MessageRoundtrip(stateMsg, stateBytes));

            var actionMsg = new NowMsgBrowserChooserAction(10, NowBrowserChooserAction.Highlight, 1);
            byte[] actionBytes =
            [
                0x09, 0x00, 0x00, 0x00, 0x22, 0x06, 0x00, 0x00, 0x0A, 0x00, 0x00, 0x00, 0x01, 0x01, 0x00, 0x00,
                0x00
            ];
            Assert.Equal(actionMsg, NowTest.MessageRoundtrip(actionMsg, actionBytes));
        }

        [Fact]
        public void EnvComplexProperties()
        {
            var battery = new NowBrowserBatteryInfo(true, 85, 1800, NowBrowserBatteryInfo.UnknownTime);
            var network = new NowBrowserNetworkInfo(true, NowBrowserNetworkType.Wifi, NowBrowserEffectiveConnectionType.FourG, false, 50_000, 25);
            var idle = new NowBrowserIdleInfo(false, true);
            var screen = new NowBrowserScreenInfo(
                new NowBrowserRect(0, 0, 1920, 1080),
                new NowBrowserRect(0, 0, 1920, 1040),
                150,
                NowBrowserScreenFlags.Primary | NowBrowserScreenFlags.HoldsWindow,
                "Main"
            );
            var env = new NowMsgBrowserEnvUpdate(
                [
                    NowBrowserEnvProperty.FromBattery(battery),
                    NowBrowserEnvProperty.FromNetwork(network),
                    NowBrowserEnvProperty.FromIdle(idle),
                    NowBrowserEnvProperty.FromScreens([screen]),
                ]
            );
            byte[] envBytes =
            [
                0x52, 0x00, 0x00, 0x00, 0x2A, 0x01, 0x00, 0x00, 0x04, 0x08, 0x00, 0x0A, 0x01, 0x55, 0x08, 0x07,
                0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x09, 0x00, 0x0C, 0x01, 0x02, 0x03, 0x00, 0x50, 0xC3, 0x00,
                0x00, 0x19, 0x00, 0x00, 0x00, 0x0A, 0x00, 0x02, 0x00, 0x01, 0x0B, 0x00, 0x2D, 0x01, 0x2B, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x80, 0x07, 0x00, 0x00, 0x38, 0x04, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x80, 0x07, 0x00, 0x00, 0x10, 0x04, 0x00, 0x00, 0x96,
                0x00, 0x00, 0x00, 0x05, 0x04, 0x4D, 0x61, 0x69, 0x6E, 0x00
            ];
            var decoded = NowTest.MessageRoundtrip(env, envBytes);
            Assert.Equal(battery, decoded.Properties[0].AsBattery());
            Assert.Equal(network, decoded.Properties[1].AsNetwork());
            Assert.Equal(idle, decoded.Properties[2].AsIdle());
            Assert.Equal([screen], decoded.Properties[3].AsScreens());
        }

        private static byte[] AppendTrailingBytesToRecord(byte[] encoded, int recordLenOffset, byte[] extra)
        {
            var oldRecordLen = encoded[recordLenOffset];
            Assert.True(oldRecordLen + extra.Length <= 0x3F);
            var insertAt = recordLenOffset + 1 + oldRecordLen;
            var result = new byte[encoded.Length + extra.Length];
            Buffer.BlockCopy(encoded, 0, result, 0, insertAt);
            Buffer.BlockCopy(extra, 0, result, insertAt, extra.Length);
            Buffer.BlockCopy(encoded, insertAt, result, insertAt + extra.Length, encoded.Length - insertAt);
            result[recordLenOffset] = (byte)(oldRecordLen + extra.Length);
            var newMsgSize = BitConverter.ToUInt32(result, 0) + (uint)extra.Length;
            BitConverter.TryWriteBytes(result.AsSpan(0, 4), newMsgSize);
            return result;
        }

        [Fact]
        public void RecordListForwardCompatIgnoresTrailingBytesPerRecord()
        {
            // 1. NowBrowserCapability in Capset: trailing bytes on first cap leave second cap and strings intact.
            var capset = new NowMsgBrowserCapset("client-v1")
                .WithPromptCaps(NowBrowserPromptCaps.Permission)
                .WithPopupCaps(NowBrowserPopupCaps.ContextMenu)
                with
            {
                Languages = "fr-CA",
            };
            var capsetBytes = Encode(capset);
            Assert.Equal(5, capsetBytes[25]);
            var capsetExt = AppendTrailingBytesToRecord(capsetBytes, 25, [0xDE, 0xAD]);
            var decodedCapset = NowMessage.Read(new NowReadCursor(capsetExt)).Deserialize<NowMsgBrowserCapset>();
            Assert.Equal(capset.Capabilities, decodedCapset.Capabilities);
            Assert.Equal("fr-CA", decodedCapset.Languages);
            Assert.Equal("client-v1", decodedCapset.ClientName);

            // 2. NowBrowserPopupItem in PopupShow: trailing bytes on first item leave second item intact.
            var show = new NowMsgBrowserPopupShow(
                1,
                new NowBrowserContext(3, 4),
                NowBrowserPopupKind.ContextMenu,
                NowBrowserPopupKeyboard.Capture,
                new NowBrowserRect(10, 20, 0, 0),
                [
                    new NowBrowserPopupItem(10, 0, NowBrowserPopupItemType.Command, NowBrowserPopupItemFlags.Enabled, 0, "Copy", "", ""),
                    new NowBrowserPopupItem(11, 0, NowBrowserPopupItemType.Command, NowBrowserPopupItemFlags.Enabled, 0, "Paste", "", ""),
                ]
            );
            var showExt = AppendTrailingBytesToRecord(Encode(show), 47, [0xFE, 0xED]);
            var decodedShow = NowMessage.Read(new NowReadCursor(showExt)).Deserialize<NowMsgBrowserPopupShow>();
            Assert.Equal(show.Items, decodedShow.Items);

            // 3. NowBrowserPickedFile in PickerFiles: trailing bytes on first file leave second file intact.
            var files = new NowMsgBrowserPickerFiles(
                2,
                [
                    new NowBrowserPickedFile(NowBrowserFileDelivery.Stream, NowBrowserPickedFileFlags.None, 10, 100, 0x8000_0001, 0, "a.txt"),
                    new NowBrowserPickedFile(NowBrowserFileDelivery.Stream, NowBrowserPickedFileFlags.None, 20, 200, 0x8000_0002, 0, "b.txt"),
                ]
            );
            var filesExt = AppendTrailingBytesToRecord(Encode(files), 13, [0xBA, 0xAD]);
            var decodedFiles = NowMessage.Read(new NowReadCursor(filesExt)).Deserialize<NowMsgBrowserPickerFiles>();
            Assert.Equal(files.Files, decodedFiles.Files);

            // 4. NowBrowserOmniboxSuggestion in OmniboxResult: trailing bytes on first suggestion leave second intact.
            var omnibox = new NowMsgBrowserOmniboxResult(
                0x8000_0002,
                ".b",
                [
                    new NowBrowserOmniboxSuggestion(NowBrowserOmniboxKind.Search, 1, "a", "d1", "a"),
                    new NowBrowserOmniboxSuggestion(NowBrowserOmniboxKind.Url, 2, "b", "d2", "b"),
                ]
            );
            var omniboxExt = AppendTrailingBytesToRecord(Encode(omnibox), 17, [0xCA, 0xFE]);
            var decodedOmnibox = NowMessage.Read(new NowReadCursor(omniboxExt)).Deserialize<NowMsgBrowserOmniboxResult>();
            Assert.Equal(omnibox.Suggestions, decodedOmnibox.Suggestions);
        }

        [Fact]
        public void PickerContactsRoundtrip()
        {
            var contact = new NowBrowserContact(["Ada"], ["a@b"], [], []);
            var rsp = new NowMsgBrowserPickerRsp(7, NowBrowserDecision.Allow, new NowBrowserPickerAnswer.Contacts([contact]));
            byte[] encoded =
            [
                0x20, 0x00, 0x00, 0x00, 0x24, 0x02, 0x00, 0x00, 0x07, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x10, 0x01, 0x0E, 0x01, 0x03, 0x41, 0x64, 0x61, 0x00,
                0x01, 0x03, 0x61, 0x40, 0x62, 0x00, 0x00, 0x00
            ];
            var decoded = NowTest.MessageRoundtrip(rsp, encoded);
            var answer = Assert.IsType<NowBrowserPickerAnswer.Contacts>(decoded.Answer(NowBrowserPickerKind.Contacts));
            var entry = Assert.Single(answer.Entries);
            Assert.Equal(["Ada"], entry.Names);
            Assert.Equal(["a@b"], entry.Emails);
            Assert.Empty(entry.Telephones);
            Assert.Empty(entry.Addresses);
        }

        [Fact]
        public void TransferCommitMessages()
        {
            var req = new NowMsgBrowserTransferCommitReq(9, 0x8000_0001);
            byte[] reqBytes = [0x08, 0x00, 0x00, 0x00, 0x25, 0x0B, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x80];
            Assert.Equal(req, NowTest.MessageRoundtrip(req, reqBytes));

            var okRsp = new NowMsgBrowserTransferCommitRsp(9);
            byte[] okBytes =
            [
                0x0E, 0x00, 0x00, 0x00, 0x25, 0x0C, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00
            ];
            var decodedOk = NowTest.MessageRoundtrip(okRsp, okBytes);
            Assert.True(decodedOk.IsSuccess);
            Assert.Equal(9u, decodedOk.RequestId);

            var errRsp = NowMsgBrowserTransferCommitRsp.FromError(
                9,
                new NowProtocolException(NowProtocolErrorCode.AccessDenied)
            );
            byte[] errBytes =
            [
                0x0E, 0x00, 0x00, 0x00, 0x25, 0x0C, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00,
                0x05, 0x00, 0x00, 0x00, 0x00, 0x00
            ];
            var decodedErr = NowTest.MessageRoundtrip(errRsp, errBytes);
            Assert.False(decodedErr.IsSuccess);
            Assert.Equal(9u, decodedErr.RequestId);
            var ex = Assert.Throws<NowProtocolException>(() => decodedErr.ThrowIfError());
            Assert.Equal(NowProtocolErrorCode.AccessDenied, ex.NowProtocolError);
        }

        [Fact]
        public void SitePermissionsRspPreservesUnknownSetting()
        {
            var rsp = new NowMsgBrowserSitePermissionsRsp(
                1,
                [
                    new NowBrowserSitePermissionEntry(
                        new NowBrowserOrigin("https://a.b", "a.b"),
                        NowBrowserPermission.Camera,
                        (NowBrowserSitePermissionSetting)0x03,
                        NowBrowserSitePermissionFlags.None,
                        "Camera"
                    ),
                ]
            );
            var encoded = Encode(rsp);
            var decoded = NowMessage.Read(new NowReadCursor(encoded)).Deserialize<NowMsgBrowserSitePermissionsRsp>();
            Assert.Equal((NowBrowserSitePermissionSetting)0x03, decoded.Entries[0].Setting);
        }

        [Fact]
        public void InvalidUtf8IsRejectedInBrowserStrings()
        {
            var encoded = Encode(new NowMsgBrowserTabStatusText(3, "ab"));
            // Replace "ab" (offsets 13..15) with invalid UTF-8 bytes 0xFF, 0xFE.
            encoded[13] = 0xFF;
            encoded[14] = 0xFE;
            var ex = Assert.Throws<NowDecodeException>(
                () => NowMessage.Read(new NowReadCursor(encoded)).Deserialize<NowMsgBrowserTabStatusText>()
            );
            Assert.Equal(NowDecodeException.ErrorKind.InvalidUtf8, ex.Kind);
        }

        [Fact]
        public void ReadCursorAdvanceChecksBounds()
        {
            var cursor = new NowReadCursor(new byte[4]);
            var ex = Assert.Throws<NowDecodeException>(() => cursor.Advance(5));
            Assert.Equal(NowDecodeException.ErrorKind.NotEnoughBytes, ex.Kind);
        }

        [Fact]
        public void PickedFileValidatesNameAndColonInRelativePath()
        {
            Assert.True(NowBrowserPickedFile.IsValidName("report.pdf"));
            foreach (var badName in new[] { ".", "..", "a/b", "a\\b", "C:file.txt", "file:stream" })
            {
                Assert.False(NowBrowserPickedFile.IsValidName(badName));
                var bad = new NowBrowserPickedFile(NowBrowserFileDelivery.Stream, NowBrowserPickedFileFlags.None, 0, 0, 1, 0, badName);
                var ex = Assert.Throws<NowEncodeException>(() => Encode(new NowMsgBrowserPickerFiles(1, [bad])));
                Assert.Equal(NowEncodeException.ErrorKind.InvalidFileName, ex.Kind);
            }

            foreach (var badPath in new[] { "C:foo", "dir/a:b", "dir/file:stream" })
            {
                Assert.False(NowBrowserPickedFile.IsValidRelativePath(badPath));
                var bad = new NowBrowserPickedFile(NowBrowserFileDelivery.Stream, NowBrowserPickedFileFlags.None, 0, 0, 1, 0, "ok.txt", badPath);
                var ex = Assert.Throws<NowEncodeException>(() => Encode(new NowMsgBrowserPickerFiles(1, [bad])));
                Assert.Equal(NowEncodeException.ErrorKind.InvalidRelativePath, ex.Kind);
            }

            // Wire decode must reject invalid name and ':' in relativePath.
            var valid = new NowBrowserPickedFile(NowBrowserFileDelivery.Stream, NowBrowserPickedFileFlags.None, 0, 0, 1, 0, "a?b", "d/x?y");
            var encoded = Encode(new NowMsgBrowserPickerFiles(1, [valid]));
            var nameQ = Array.IndexOf(encoded, (byte)'?');
            var badNameWire = (byte[])encoded.Clone();
            badNameWire[nameQ] = (byte)'/';
            Assert.Equal(
                NowDecodeException.ErrorKind.InvalidFileName,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(badNameWire)).Deserialize<NowMsgBrowserPickerFiles>()).Kind
            );

            var badColonNameWire = (byte[])encoded.Clone();
            badColonNameWire[nameQ] = (byte)':';
            Assert.Equal(
                NowDecodeException.ErrorKind.InvalidFileName,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(badColonNameWire)).Deserialize<NowMsgBrowserPickerFiles>()).Kind
            );

            var pathQ = Array.LastIndexOf(encoded, (byte)'?');
            var badPathWire = (byte[])encoded.Clone();
            badPathWire[pathQ] = (byte)':';
            Assert.Equal(
                NowDecodeException.ErrorKind.InvalidRelativePath,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(badPathWire)).Deserialize<NowMsgBrowserPickerFiles>()).Kind
            );
        }

        [Fact]
        public void TransferReadRspEnforces64kLimit()
        {
            var maxOk = new NowMsgBrowserTransferReadRsp(1, new byte[NowMsgBrowserTransferReadReq.MaxChunkSize], false);
            var decodedOk = NowMessage.Read(new NowReadCursor(Encode(maxOk))).Deserialize<NowMsgBrowserTransferReadRsp>();
            Assert.Equal(maxOk.Data.Length, decodedOk.Data.Length);

            var tooLarge = new NowMsgBrowserTransferReadRsp(1, new byte[NowMsgBrowserTransferReadReq.MaxChunkSize + 1], false);
            Assert.Equal(
                NowEncodeException.ErrorKind.TransferChunkTooLarge,
                Assert.Throws<NowEncodeException>(() => Encode(tooLarge)).Kind
            );

            var bodySize = 4u + 10u + 3u + (NowMsgBrowserTransferReadReq.MaxChunkSize + 1);
            var wire = new byte[8 + bodySize];
            BitConverter.TryWriteBytes(wire.AsSpan(0, 4), bodySize);
            wire[4] = NowBrowserMessageClass.Transfer;
            wire[5] = (byte)BrowserTransferMessageKind.ReadRsp;
            wire[8] = 1; // requestId = 1
            // VarU32 for 65537 = 0x010001 -> [0x81, 0x00, 0x01]
            wire[22] = 0x81;
            wire[23] = 0x00;
            wire[24] = 0x01;
            Assert.Equal(
                NowDecodeException.ErrorKind.TransferChunkTooLarge,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(wire)).Deserialize<NowMsgBrowserTransferReadRsp>()).Kind
            );

            // Wire WriteReq carrying 65,537 bytes must reject before allocating.
            var writeBodySize = 16u + 3u + (NowMsgBrowserTransferReadReq.MaxChunkSize + 1);
            var writeWire = new byte[8 + writeBodySize];
            BitConverter.TryWriteBytes(writeWire.AsSpan(0, 4), writeBodySize);
            writeWire[4] = NowBrowserMessageClass.Transfer;
            writeWire[5] = (byte)BrowserTransferMessageKind.WriteReq;
            writeWire[8] = 1; // requestId = 1
            writeWire[12] = 2; // streamId = 2
            writeWire[24] = 0x81;
            writeWire[25] = 0x00;
            writeWire[26] = 0x01;
            Assert.Equal(
                NowDecodeException.ErrorKind.TransferChunkTooLarge,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(writeWire)).Deserialize<NowMsgBrowserTransferWriteReq>()).Kind
            );

            // Wire Push carrying 65,537 bytes must reject before allocating.
            var pushBodySize = 4u + 3u + (NowMsgBrowserTransferReadReq.MaxChunkSize + 1);
            var pushWire = new byte[8 + pushBodySize];
            BitConverter.TryWriteBytes(pushWire.AsSpan(0, 4), pushBodySize);
            pushWire[4] = NowBrowserMessageClass.Transfer;
            pushWire[5] = (byte)BrowserTransferMessageKind.Push;
            pushWire[8] = 2; // streamId = 2
            pushWire[12] = 0x81;
            pushWire[13] = 0x00;
            pushWire[14] = 0x01;
            Assert.Equal(
                NowDecodeException.ErrorKind.TransferChunkTooLarge,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(pushWire)).Deserialize<NowMsgBrowserTransferPush>()).Kind
            );
        }

        [Fact]
        public void ImagePutEnforcesInvariants()
        {
            byte[] png = [0x89, 0x50, 0x4E, 0x47];
            NowMsgBrowserImagePut[] invalid =
            [
                new(1, 0, 16, 100, png),
                new(1, 16, 0, 100, png),
                new(1, 16, 16, 0, png),
                new(1, 16, 16, 100, []),
            ];
            foreach (var msg in invalid)
            {
                Assert.Equal(
                    NowEncodeException.ErrorKind.InvalidImage,
                    Assert.Throws<NowEncodeException>(() => Encode(msg)).Kind
                );
            }

            var valid = Encode(new NowMsgBrowserImagePut(1, 16, 16, 100, png));

            var zeroW = (byte[])valid.Clone();
            BitConverter.TryWriteBytes(zeroW.AsSpan(12, 2), (ushort)0);
            Assert.Equal(
                NowDecodeException.ErrorKind.InvalidImage,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(zeroW)).Deserialize<NowMsgBrowserImagePut>()).Kind
            );

            var zeroH = (byte[])valid.Clone();
            BitConverter.TryWriteBytes(zeroH.AsSpan(14, 2), (ushort)0);
            Assert.Equal(
                NowDecodeException.ErrorKind.InvalidImage,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(zeroH)).Deserialize<NowMsgBrowserImagePut>()).Kind
            );

            var zeroScale = (byte[])valid.Clone();
            BitConverter.TryWriteBytes(zeroScale.AsSpan(16, 4), 0u);
            Assert.Equal(
                NowDecodeException.ErrorKind.InvalidImage,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(zeroScale)).Deserialize<NowMsgBrowserImagePut>()).Kind
            );

            var emptyData = valid[..21];
            emptyData[20] = 0;
            BitConverter.TryWriteBytes(emptyData.AsSpan(0, 4), (uint)(emptyData.Length - 8));
            Assert.Equal(
                NowDecodeException.ErrorKind.InvalidImage,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(emptyData)).Deserialize<NowMsgBrowserImagePut>()).Kind
            );
        }

        [Fact]
        public void NotificationShowEnforces256ActionsLimit()
        {
            var id = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
            var origin = new NowBrowserOrigin("https://a.b", "a.b");
            var action = new NowBrowserNotificationAction(NowBrowserNotificationActionKind.Button, 0, "A");

            var maxOk = new NowMsgBrowserNotificationShow(
                id,
                1,
                origin,
                "T",
                "B",
                Actions: Enumerable.Repeat(action, NowMsgBrowserNotificationShow.MaxActions).ToList()
            );
            var encoded = Encode(maxOk);
            var decoded = NowMessage.Read(new NowReadCursor(encoded)).Deserialize<NowMsgBrowserNotificationShow>();
            Assert.Equal(NowMsgBrowserNotificationShow.MaxActions, decoded.ActionList.Count);

            var tooMany = maxOk with { Actions = Enumerable.Repeat(action, NowMsgBrowserNotificationShow.MaxActions + 1).ToList() };
            Assert.Equal(
                NowEncodeException.ErrorKind.TooManyNotificationActions,
                Assert.Throws<NowEncodeException>(() => Encode(tooMany)).Kind
            );

            byte[] actionRecord = [0x0A, 0, 0, 0, 0, 0, 1, (byte)'A', 0, 0, 0];
            Assert.Equal(actionRecord, encoded[^actionRecord.Length..]);
            var countOffset = encoded.Length - 256 * actionRecord.Length - 2;
            Assert.Equal(0x41, encoded[countOffset]);
            Assert.Equal(0x00, encoded[countOffset + 1]);
            var overWire = new byte[encoded.Length + actionRecord.Length];
            Buffer.BlockCopy(encoded, 0, overWire, 0, encoded.Length);
            overWire[countOffset + 1] = 0x01;
            Buffer.BlockCopy(actionRecord, 0, overWire, encoded.Length, actionRecord.Length);
            BitConverter.TryWriteBytes(overWire.AsSpan(0, 4), (uint)(overWire.Length - 8));
            Assert.Equal(
                NowDecodeException.ErrorKind.TooManyNotificationActions,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(overWire)).Deserialize<NowMsgBrowserNotificationShow>()).Kind
            );
        }

        [Fact]
        public void PickerRspErrorShortCircuitsAnswerToEmpty()
        {
            var errRsp = NowMsgBrowserPickerRsp.FromError(5, new NowProtocolException(NowProtocolErrorCode.Internal));
            var encoded = Encode(errRsp);
            Assert.Equal(0, encoded[22]);
            encoded[22] = 1; // flip decision to Allow
            var decoded = NowMessage.Read(new NowReadCursor(encoded)).Deserialize<NowMsgBrowserPickerRsp>();
            Assert.False(decoded.IsSuccess);
            Assert.IsType<NowBrowserPickerAnswer.Empty>(decoded.Answer(NowBrowserPickerKind.Color));
        }

        [Fact]
        public void ReadWithMaxMessageSizeAndForbiddenChannelCapset()
        {
            var encoded = Encode(new NowMsgBrowserTabClosed(42));
            Assert.Equal(12, encoded.Length);

            var view = NowMessage.Read(new NowReadCursor(encoded), 12);
            Assert.Equal(12u, view.FrameSize);
            Assert.False(view.IsForbiddenChannelCapset());

            var ex = Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(encoded), 11));
            Assert.Equal(NowDecodeException.ErrorKind.MessageTooLarge, ex.Kind);

            byte[] overflowHeader = [0xFF, 0xFF, 0xFF, 0xFF, 0x21, 0x02, 0x00, 0x00];
            Assert.Equal(
                NowDecodeException.ErrorKind.MessageTooLarge,
                Assert.Throws<NowDecodeException>(() => NowMessage.Read(new NowReadCursor(overflowHeader), uint.MaxValue)).Kind
            );

            byte[] forbiddenCapset = [0x00, 0x00, 0x00, 0x00, 0x10, 0x01, 0x00, 0x00];
            var capsetView = NowMessage.Read(new NowReadCursor(forbiddenCapset), NowBrowser.DefaultMaxMessageSize);
            Assert.True(capsetView.IsForbiddenChannelCapset());
            Assert.True(NowBrowser.IsForbiddenChannelCapset(capsetView));
        }

        [Fact]
        public void NowStatusIgnoresReservedHighByteAndNowGuidThrowsDecodeException()
        {
            var rsp = NowMsgBrowserTransferWriteRsp.FromError(3, new NowProtocolException(NowProtocolErrorCode.NotFound));
            var encoded = Encode(rsp);
            Assert.Equal(0x01, encoded[14]);
            Assert.Equal(0x00, encoded[15]);
            encoded[15] = 0xAB;
            var decoded = NowMessage.Read(new NowReadCursor(encoded)).Deserialize<NowMsgBrowserTransferWriteRsp>();
            var ex = Assert.Throws<NowProtocolException>(() => decoded.ThrowIfError());
            Assert.Equal(NowProtocolErrorCode.NotFound, ex.NowProtocolError);

            // Invalid GUID in NotificationClose must throw NowDecodeException(InvalidGuid), not FormatException.
            byte[] badGuidMsg =
            [
                0x06, 0x00, 0x00, 0x00, 0x27, 0x02, 0x00, 0x00, 0x04, (byte)'n', (byte)'o', (byte)'p', (byte)'e', 0x00
            ];
            var guidEx = Assert.Throws<NowDecodeException>(
                () => NowMessage.Read(new NowReadCursor(badGuidMsg)).Deserialize<NowMsgBrowserNotificationClose>()
            );
            Assert.Equal(NowDecodeException.ErrorKind.InvalidGuid, guidEx.Kind);
        }

        [Fact]
        public void CSharpApiParityHelpers()
        {
            // EnvProperty 7 helpers + ColorScheme & Contrast enums.
            var props = new[]
            {
                NowBrowserEnvProperty.FromColorScheme(NowBrowserColorScheme.Dark),
                NowBrowserEnvProperty.FromContrast(NowBrowserContrast.ForcedColors),
                NowBrowserEnvProperty.FromReducedMotion(true),
                NowBrowserEnvProperty.FromReducedTransparency(false),
                NowBrowserEnvProperty.FromAccentColor(0x1122_33FF),
                NowBrowserEnvProperty.FromTextScale(125),
                NowBrowserEnvProperty.FromContentLanguages("fr-CA,en"),
            };
            var env = NowMessage.Read(new NowReadCursor(Encode(new NowMsgBrowserEnvUpdate(props)))).Deserialize<NowMsgBrowserEnvUpdate>();
            Assert.Equal(NowBrowserColorScheme.Dark, env.Properties[0].AsColorScheme());
            Assert.Equal(NowBrowserContrast.ForcedColors, env.Properties[1].AsContrast());
            Assert.Equal(true, env.Properties[2].AsReducedMotion());
            Assert.Equal(false, env.Properties[3].AsReducedTransparency());
            Assert.Equal(0x1122_33FFu, env.Properties[4].AsAccentColor());
            Assert.Equal(125u, env.Properties[5].AsTextScale());
            Assert.Equal("fr-CA,en", env.Properties[6].AsContentLanguages());

            // Edit* constants on NowMsgBrowserTabCommand.
            Assert.Equal(1u, NowMsgBrowserTabCommand.EditUndo);
            Assert.Equal(2u, NowMsgBrowserTabCommand.EditRedo);
            Assert.Equal(3u, NowMsgBrowserTabCommand.EditCut);
            Assert.Equal(4u, NowMsgBrowserTabCommand.EditCopy);
            Assert.Equal(5u, NowMsgBrowserTabCommand.EditPaste);
            Assert.Equal(6u, NowMsgBrowserTabCommand.EditPastePlainText);
            Assert.Equal(7u, NowMsgBrowserTabCommand.EditSelectAll);
            Assert.Equal(8u, NowMsgBrowserTabCommand.EditDelete);

            // ChangesSince() on NowMsgBrowserTabState.
            var previous = SampleTabState();
            Assert.Equal(NowBrowserTabChanged.None, previous.ChangesSince(previous));
            var next = previous with
            {
                Context = previous.Context with { DocumentId = 8 },
                State = previous.State & ~NowBrowserTabFlags.Active,
                Title = "U",
                Origin = new NowBrowserOrigin("https://c.d", "c.d"),
            };
            Assert.Equal(
                NowBrowserTabChanged.Title | NowBrowserTabChanged.Url | NowBrowserTabChanged.State | NowBrowserTabChanged.Document,
                next.ChangesSince(previous)
            );

            // IsSuccess on PickerRsp, CredFillRsp, CredSaveRsp, CertSelectRsp, CertSignRsp.
            var protoErr = new NowProtocolException(NowProtocolErrorCode.Internal);
            Assert.True(new NowMsgBrowserPickerRsp(1, NowBrowserDecision.Dismiss, new NowBrowserPickerAnswer.Empty()).IsSuccess);
            Assert.False(NowMsgBrowserPickerRsp.FromError(1, protoErr).IsSuccess);
            Assert.True(new NowMsgBrowserCredFillRsp(1, []).IsSuccess);
            Assert.False(NowMsgBrowserCredFillRsp.FromError(1, protoErr).IsSuccess);
            Assert.True(new NowMsgBrowserCredSaveRsp(1, NowBrowserDecision.Allow).IsSuccess);
            Assert.False(NowMsgBrowserCredSaveRsp.FromError(1, protoErr).IsSuccess);
            Assert.True(new NowMsgBrowserCertSelectRsp(1, NowBrowserDecision.Deny, 0, [], []).IsSuccess);
            Assert.False(NowMsgBrowserCertSelectRsp.FromError(1, protoErr).IsSuccess);
            Assert.True(new NowMsgBrowserCertSignRsp(1, [0x01]).IsSuccess);
            Assert.False(NowMsgBrowserCertSignRsp.FromError(1, protoErr).IsSuccess);

            // CertSignReq / CertSignRsp ToString redaction.
            var signReq = new NowMsgBrowserCertSignReq(5, 0x8000_0005, 0x0403, [0xDE, 0xAD, 0xBE]);
            Assert.Contains("InputLength = 3", signReq.ToString());
            var signRsp = new NowMsgBrowserCertSignRsp(5, [0xBE, 0xEF]);
            Assert.Contains("SignatureLength = 2", signRsp.ToString());
        }
    }
}