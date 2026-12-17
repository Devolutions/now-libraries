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
                reply with { VersionMinor = 1 },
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

            // The second capability's class byte is at offset 30.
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
            Assert.Equal(NowBrowserMessageClass.Popup, encoded[30]);
            encoded[30] = NowBrowserMessageClass.Prompt;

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
                0x39, 0x00, 0x00, 0x00, 0x22, 0x01, 0x01, 0x00, 0x07, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
                0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0B, 0x68, 0x74, 0x74, 0x70, 0x73,
                0x3A, 0x2F, 0x2F, 0x61, 0x2E, 0x62, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x0E, 0x05, 0x00, 0x00, 0x00, 0x01, 0x06, 0x00, 0x00, 0x00, 0x01, 0x63, 0x00, 0x00,
                0x00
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
                0x2B, 0x00, 0x00, 0x00, 0x21, 0x09, 0x00, 0x00, 0x01, 0x00, 0x00, 0x80, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x01,
                0x41, 0x00, 0x03, 0x61, 0x2E, 0x62, 0x00, 0x09, 0x00, 0x00, 0x00, 0x01, 0x42, 0x00, 0x03, 0x63,
                0x2E, 0x64, 0x00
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
            // currentIndex is the index of the current entry in entries, so a success without one is
            // malformed.
            var entry = new NowBrowserHistoryEntry(0, "", "");
            Assert.Throws<ArgumentOutOfRangeException>(() => new NowMsgBrowserTabHistoryRsp(1, 2, [entry, entry]));
            Assert.Throws<ArgumentOutOfRangeException>(() => new NowMsgBrowserTabHistoryRsp(1, 0, []));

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
                0x19, 0x00, 0x00, 0x00, 0x21, 0x0B, 0x01, 0x00, 0x02, 0x00, 0x00, 0x80, 0x02, 0x2E, 0x62, 0x00,
                0x01, 0x03, 0x09, 0x00, 0x00, 0x00, 0x02, 0x61, 0x62, 0x00, 0x01, 0x53, 0x00, 0x02, 0x61, 0x62,
                0x00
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
            // kind is at offset 17, after the header, requestId, inlineCompletion and the list count.
            var encoded = Encode(SampleOmniboxResult());
            Assert.Equal(3, encoded[17]);
            encoded[17] = 0x42;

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
    }
}