using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// The question a prompt request asks. Its kind decides the payload's encoding.
    /// </summary>
    public abstract record NowBrowserPromptPayload
    {
        private protected NowBrowserPromptPayload()
        {
        }

        public abstract NowBrowserPromptKind Kind { get; }

        internal abstract uint Size { get; }

        internal abstract void Serialize(NowWriteCursor cursor);

        /// <summary>
        /// A permission prompt, with the answer scopes the server accepts.
        /// </summary>
        public sealed record Permission(NowBrowserScope Scopes, IReadOnlyList<NowBrowserPermissionRequest> Permissions)
            : NowBrowserPromptPayload
        {
            public override NowBrowserPromptKind Kind => NowBrowserPromptKind.Permission;

            internal override uint Size => Permissions.Aggregate(
                4 + NowVarU32.LengthOf((uint)Permissions.Count),
                (size, permission) =>
                    size + 4 + NowVarStr.LengthOf(permission.Label) + NowVarStr.LengthOf(permission.Detail)
            );

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteUint32Le((uint)Scopes);
                cursor.WriteVarU32((uint)Permissions.Count);
                foreach (var permission in Permissions)
                {
                    cursor.WriteUint16Le((ushort)permission.Permission);
                    cursor.WriteUint16Le(permission.Optional ? (ushort)1 : (ushort)0);
                    cursor.WriteVarStr(permission.Label);
                    cursor.WriteVarStr(permission.Detail);
                }
            }
        }

        /// <summary>
        /// A JavaScript dialog. The message is page-controlled, except for leave-page dialogs; the
        /// default value is the default text of a JavaScript prompt.
        /// </summary>
        public sealed record JsDialog(NowBrowserJsDialog Dialog, string Message, string DefaultValue)
            : NowBrowserPromptPayload
        {
            public override NowBrowserPromptKind Kind => Dialog switch
            {
                NowBrowserJsDialog.Alert => NowBrowserPromptKind.JsAlert,
                NowBrowserJsDialog.Confirm => NowBrowserPromptKind.JsConfirm,
                NowBrowserJsDialog.Prompt => NowBrowserPromptKind.JsPrompt,
                _ => NowBrowserPromptKind.LeavePage,
            };

            internal override uint Size => NowVarStr.LengthOf(Message) + NowVarStr.LengthOf(DefaultValue);

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteVarStr(Message);
                cursor.WriteVarStr(DefaultValue);
            }
        }

        /// <summary>
        /// An HTTP sign-in prompt. Flags: 0x01 proxy, 0x02 the previous attempt failed, 0x04 the
        /// connection is not secure.
        /// </summary>
        public sealed record HttpAuth(byte Flags, string Realm, string Scheme) : NowBrowserPromptPayload
        {
            public override NowBrowserPromptKind Kind => NowBrowserPromptKind.HttpAuth;

            internal override uint Size => 1 + NowVarStr.LengthOf(Realm) + NowVarStr.LengthOf(Scheme);

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteByte(Flags);
                cursor.WriteVarStr(Realm);
                cursor.WriteVarStr(Scheme);
            }
        }

        /// <summary>
        /// A confirmation the browser asks before acting.
        /// </summary>
        public sealed record Confirmation(ushort ConfirmationKind, uint Count, string Subject, string Message)
            : NowBrowserPromptPayload
        {
            public override NowBrowserPromptKind Kind => NowBrowserPromptKind.Confirmation;

            internal override uint Size => 6 + NowVarStr.LengthOf(Subject) + NowVarStr.LengthOf(Message);

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteUint16Le(ConfirmationKind);
                cursor.WriteUint32Le(Count);
                cursor.WriteVarStr(Subject);
                cursor.WriteVarStr(Message);
            }
        }

        /// <summary>
        /// A kind this library does not model, as encoded.
        /// </summary>
        public sealed record Other(NowBrowserPromptKind OtherKind, byte[] Payload) : NowBrowserPromptPayload
        {
            public override NowBrowserPromptKind Kind => OtherKind;

            internal override uint Size => (uint)Payload.Length;

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteBytes(Payload);
            }
        }

        internal static NowBrowserPromptPayload Deserialize(NowBrowserPromptKind kind, NowReadCursor cursor)
        {
            switch (kind)
            {
                case NowBrowserPromptKind.Permission:
                    {
                        cursor.EnsureEnoughBytes(4);
                        var scopes = (NowBrowserScope)(cursor.ReadUInt32Le() & 0x7);
                        var count = cursor.ReadCount();
                        var permissions = new List<NowBrowserPermissionRequest>();
                        for (var i = 0; i < count; i++)
                        {
                            cursor.EnsureEnoughBytes(4);
                            var permission = (NowBrowserPermission)cursor.ReadUInt16Le();
                            var optional = (cursor.ReadUInt16Le() & 0x0001) != 0;
                            var label = cursor.ReadVarStr();
                            var detail = cursor.ReadVarStr();
                            permissions.Add(new NowBrowserPermissionRequest(permission, optional, label, detail));
                        }

                        return new Permission(scopes, permissions);
                    }
                case NowBrowserPromptKind.JsAlert:
                case NowBrowserPromptKind.JsConfirm:
                case NowBrowserPromptKind.JsPrompt:
                case NowBrowserPromptKind.LeavePage:
                    {
                        var dialog = kind switch
                        {
                            NowBrowserPromptKind.JsAlert => NowBrowserJsDialog.Alert,
                            NowBrowserPromptKind.JsConfirm => NowBrowserJsDialog.Confirm,
                            NowBrowserPromptKind.JsPrompt => NowBrowserJsDialog.Prompt,
                            _ => NowBrowserJsDialog.LeavePage,
                        };
                        var message = cursor.ReadVarStr();
                        var defaultValue = cursor.ReadVarStr();
                        return new JsDialog(dialog, message, defaultValue);
                    }
                case NowBrowserPromptKind.HttpAuth:
                    {
                        var flags = cursor.ReadByte();
                        var realm = cursor.ReadVarStr();
                        var scheme = cursor.ReadVarStr();
                        return new HttpAuth(flags, realm, scheme);
                    }
                case NowBrowserPromptKind.Confirmation:
                    {
                        cursor.EnsureEnoughBytes(6);
                        var confirmation = cursor.ReadUInt16Le();
                        var count = cursor.ReadUInt32Le();
                        var subject = cursor.ReadVarStr();
                        var message = cursor.ReadVarStr();
                        return new Confirmation(confirmation, count, subject, message);
                    }
                default:
                    return new Other(kind, cursor.Remaining().ToArray());
            }
        }
    }

    /// <summary>
    /// What the user answered beyond the decision.
    /// </summary>
    public abstract record NowBrowserPromptAnswer
    {
        private protected NowBrowserPromptAnswer()
        {
        }

        internal abstract uint Size { get; }

        internal abstract void Serialize(NowWriteCursor cursor);

        /// <summary>
        /// No answer beyond the decision.
        /// </summary>
        public sealed record None : NowBrowserPromptAnswer
        {
            public static None Instance { get; } = new();

            internal override uint Size => 0;

            internal override void Serialize(NowWriteCursor cursor)
            {
            }
        }

        /// <summary>
        /// A permission prompt's answer: the scope chosen and one decision per requested permission.
        /// </summary>
        public sealed record Permission(NowBrowserScope Scope, IReadOnlyList<NowBrowserDecision> Answers)
            : NowBrowserPromptAnswer
        {
            internal override uint Size => 4 + NowVarU32.LengthOf((uint)Answers.Count) + (uint)Answers.Count;

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteUint32Le((uint)Scope);
                cursor.WriteVarU32((uint)Answers.Count);
                foreach (var answer in Answers)
                {
                    cursor.WriteByte((byte)answer);
                }
            }
        }

        /// <summary>
        /// The text entered in a JavaScript prompt.
        /// </summary>
        public sealed record Text(string Value) : NowBrowserPromptAnswer
        {
            internal override uint Size => NowVarStr.LengthOf(Value);

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteVarStr(Value);
            }
        }

        /// <summary>
        /// HTTP sign-in credentials. The password is left out of the string form.
        /// </summary>
        public sealed record Credentials(string Username, string Password) : NowBrowserPromptAnswer
        {
            internal override uint Size => NowVarStr.LengthOf(Username) + NowVarStr.LengthOf(Password);

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteVarStr(Username);
                cursor.WriteVarStr(Password);
            }

            public override string ToString()
            {
                return $"Credentials {{ Username = {Username} }}";
            }
        }

        /// <summary>
        /// Decodes the answer to a prompt of the given kind from a successful response's payload. A
        /// payload the kind requires for the decision must be present: every permission answer has
        /// one, and so does an allowed JavaScript prompt or HTTP sign-in.
        /// </summary>
        public static NowBrowserPromptAnswer Deserialize(
            NowBrowserPromptKind kind,
            NowBrowserDecision decision,
            ArraySegment<byte> payload
        )
        {
            if (payload.Count == 0)
            {
                var required = kind == NowBrowserPromptKind.Permission
                    || (decision == NowBrowserDecision.Allow
                        && kind is (NowBrowserPromptKind.JsPrompt or NowBrowserPromptKind.HttpAuth));
                if (required)
                {
                    throw new NowDecodeException(NowDecodeException.ErrorKind.MissingAnswerPayload);
                }

                return None.Instance;
            }

            var cursor = new NowReadCursor(payload);

            if (kind == NowBrowserPromptKind.Permission)
            {
                cursor.EnsureEnoughBytes(4);
                var scope = (NowBrowserScope)(cursor.ReadUInt32Le() & 0x7);
                var count = cursor.ReadCount();
                var answers = new List<NowBrowserDecision>();
                for (var i = 0; i < count; i++)
                {
                    answers.Add(cursor.ReadDecision());
                }

                return new Permission(scope, answers);
            }

            if (kind == NowBrowserPromptKind.JsPrompt && decision == NowBrowserDecision.Allow)
            {
                return new Text(cursor.ReadVarStr());
            }

            if (kind == NowBrowserPromptKind.HttpAuth && decision == NowBrowserDecision.Allow)
            {
                var username = cursor.ReadVarStr();
                var password = cursor.ReadVarStr();
                return new Credentials(username, password);
            }

            throw new NowDecodeException(NowDecodeException.ErrorKind.UnexpectedAnswerPayload);
        }
    }
}