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
            private static uint EntrySize(NowBrowserPermissionRequest permission) =>
                NowBrowserWire.CheckedSize(() => checked(4 + NowVarStr.LengthOf(permission.Label) + NowVarStr.LengthOf(permission.Detail)));

            public override NowBrowserPromptKind Kind => NowBrowserPromptKind.Permission;

            internal override uint Size => NowBrowserWire.CheckedSize(() => Permissions.Aggregate(
                checked(4 + NowVarU32.LengthOf((uint)Permissions.Count)),
                (size, permission) => checked(size + NowBrowserWire.RecordSize(EntrySize(permission)))
            ));

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteUint32Le((uint)Scopes);
                cursor.WriteVarU32((uint)Permissions.Count);
                foreach (var permission in Permissions)
                {
                    cursor.WriteRecord(EntrySize(permission), record =>
                    {
                        record.EnsureEnoughBytes(4);
                        record.WriteUint16Le((ushort)permission.Permission);
                        record.WriteUint16Le(permission.Optional ? (ushort)1 : (ushort)0);
                        record.WriteBrowserStr(permission.Label);
                        record.WriteBrowserStr(permission.Detail);
                    });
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

            internal override uint Size => NowBrowserWire.CheckedSize(() => checked(NowVarStr.LengthOf(Message) + NowVarStr.LengthOf(DefaultValue)));

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteBrowserStr(Message);
                cursor.WriteBrowserStr(DefaultValue);
            }
        }

        /// <summary>
        /// An HTTP sign-in prompt. Flags: 0x01 proxy, 0x02 the previous attempt failed, 0x04 the
        /// connection is not secure.
        /// </summary>
        public sealed record HttpAuth(byte Flags, string Realm, string Scheme) : NowBrowserPromptPayload
        {
            public override NowBrowserPromptKind Kind => NowBrowserPromptKind.HttpAuth;

            internal override uint Size => NowBrowserWire.CheckedSize(() => checked(1 + NowVarStr.LengthOf(Realm) + NowVarStr.LengthOf(Scheme)));

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteByte(Flags);
                cursor.WriteBrowserStr(Realm);
                cursor.WriteBrowserStr(Scheme);
            }
        }

        /// <summary>
        /// A confirmation the browser asks before acting.
        /// </summary>
        public sealed record Confirmation(ushort ConfirmationKind, uint Count, string Subject, string Message)
            : NowBrowserPromptPayload
        {
            public override NowBrowserPromptKind Kind => NowBrowserPromptKind.Confirmation;

            internal override uint Size => NowBrowserWire.CheckedSize(() => checked(6 + NowVarStr.LengthOf(Subject) + NowVarStr.LengthOf(Message)));

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteUint16Le(ConfirmationKind);
                cursor.WriteUint32Le(Count);
                cursor.WriteBrowserStr(Subject);
                cursor.WriteBrowserStr(Message);
            }
        }

        /// <summary>
        /// A device or capture source chooser prompt.
        /// </summary>
        public sealed record Chooser(NowBrowserChooserKind ChooserKind, NowBrowserChooserFlags Flags, string Message)
            : NowBrowserPromptPayload
        {
            public override NowBrowserPromptKind Kind => NowBrowserPromptKind.Chooser;

            internal override uint Size => NowBrowserWire.CheckedSize(() => checked(2 + NowVarStr.LengthOf(Message)));

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.EnsureEnoughBytes(2);
                cursor.WriteByte((byte)ChooserKind);
                cursor.WriteByte((byte)Flags);
                cursor.WriteBrowserStr(Message);
            }
        }

        /// <summary>
        /// A federated sign-in (FedCM) account chooser prompt.
        /// </summary>
        public sealed record Identity(NowBrowserOrigin Provider, IReadOnlyList<NowBrowserIdentityAccount> Accounts)
            : NowBrowserPromptPayload
        {
            public override NowBrowserPromptKind Kind => NowBrowserPromptKind.Identity;

            internal override uint Size => NowBrowserWire.CheckedSize(() => checked(
                Provider.Size
                + NowVarU32.LengthOf((uint)Accounts.Count)
                + Accounts.Aggregate(0u, (size, account) => checked(size + NowBrowserWire.RecordSize(account.Size)))
            ));

            internal override void Serialize(NowWriteCursor cursor)
            {
                Provider.Serialize(cursor);
                cursor.WriteVarU32((uint)Accounts.Count);
                foreach (var account in Accounts)
                {
                    cursor.WriteRecord(account.Size, account.Serialize);
                }
            }
        }

        /// <summary>
        /// A web app installation prompt.
        /// </summary>
        public sealed record AppInstall(string Name, string StartUrl, uint Icon) : NowBrowserPromptPayload
        {
            public override NowBrowserPromptKind Kind => NowBrowserPromptKind.AppInstall;

            internal override uint Size => NowBrowserWire.CheckedSize(() => checked(NowVarStr.LengthOf(Name) + NowVarStr.LengthOf(StartUrl) + 4));

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteBrowserStr(Name);
                cursor.WriteBrowserStr(StartUrl);
                cursor.EnsureEnoughBytes(4);
                cursor.WriteUint32Le(Icon);
            }
        }

        /// <summary>
        /// A kind this library does not model, as its payload encodes it.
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
                        var scopes = (NowBrowserScope)cursor.ReadUInt32Le();
                        var count = cursor.ReadCount();
                        var permissions = new List<NowBrowserPermissionRequest>();
                        for (var i = 0; i < count; i++)
                        {
                            permissions.Add(cursor.ReadRecord(record =>
                            {
                                record.EnsureEnoughBytes(4);
                                var permission = (NowBrowserPermission)record.ReadUInt16Le();
                                var optional = (record.ReadUInt16Le() & 0x0001) != 0;
                                var label = record.ReadBrowserStr();
                                var detail = record.ReadBrowserStr();
                                return new NowBrowserPermissionRequest(permission, optional, label, detail);
                            }));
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
                        var message = cursor.ReadBrowserStr();
                        var defaultValue = cursor.ReadBrowserStr();
                        return new JsDialog(dialog, message, defaultValue);
                    }
                case NowBrowserPromptKind.HttpAuth:
                    {
                        var flags = cursor.ReadByte();
                        var realm = cursor.ReadBrowserStr();
                        var scheme = cursor.ReadBrowserStr();
                        return new HttpAuth(flags, realm, scheme);
                    }
                case NowBrowserPromptKind.Confirmation:
                    {
                        cursor.EnsureEnoughBytes(6);
                        var confirmation = cursor.ReadUInt16Le();
                        var count = cursor.ReadUInt32Le();
                        var subject = cursor.ReadBrowserStr();
                        var message = cursor.ReadBrowserStr();
                        return new Confirmation(confirmation, count, subject, message);
                    }
                case NowBrowserPromptKind.Chooser:
                    {
                        cursor.EnsureEnoughBytes(2);
                        var chooserKind = (NowBrowserChooserKind)cursor.ReadByte();
                        var flags = (NowBrowserChooserFlags)cursor.ReadByte();
                        var message = cursor.ReadBrowserStr();
                        return new Chooser(chooserKind, flags, message);
                    }
                case NowBrowserPromptKind.Identity:
                    {
                        var provider = NowBrowserOrigin.Deserialize(cursor);
                        var count = cursor.ReadCount();
                        var accounts = new List<NowBrowserIdentityAccount>();
                        for (var i = 0; i < count; i++)
                        {
                            accounts.Add(cursor.ReadRecord(NowBrowserIdentityAccount.Deserialize));
                        }

                        return new Identity(provider, accounts);
                    }
                case NowBrowserPromptKind.AppInstall:
                    {
                        var name = cursor.ReadBrowserStr();
                        var startUrl = cursor.ReadBrowserStr();
                        cursor.EnsureEnoughBytes(4);
                        var icon = cursor.ReadUInt32Le();
                        return new AppInstall(name, startUrl, icon);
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
            internal override uint Size => NowBrowserWire.CheckedSize(() => checked(4 + NowVarU32.LengthOf((uint)Answers.Count) + (uint)Answers.Count));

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
                cursor.WriteBrowserStr(Value);
            }
        }

        /// <summary>
        /// HTTP sign-in credentials. The password is left out of the string form.
        /// </summary>
        public sealed record Credentials(string Username, string Password) : NowBrowserPromptAnswer
        {
            internal override uint Size => NowBrowserWire.CheckedSize(() => checked(NowVarStr.LengthOf(Username) + NowVarStr.LengthOf(Password)));

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteBrowserStr(Username);
                cursor.WriteBrowserStr(Password);
            }

            public override string ToString()
            {
                return $"Credentials {{ Username = {Username} }}";
            }
        }

        /// <summary>
        /// The items chosen in a chooser. Flags: 0x01 share audio, for capture sources.
        /// </summary>
        public sealed record Chooser(IReadOnlyList<uint> Items, byte Flags) : NowBrowserPromptAnswer
        {
            internal override uint Size => NowBrowserWire.CheckedSize(() => checked(NowVarU32.LengthOf((uint)Items.Count) + (uint)Items.Count * 4 + 1));

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteVarU32((uint)Items.Count);
                foreach (var item in Items)
                {
                    cursor.WriteUint32Le(item);
                }

                cursor.WriteByte(Flags);
            }
        }

        /// <summary>
        /// The identifier of the account chosen in an identity account chooser.
        /// </summary>
        public sealed record Account(string AccountId) : NowBrowserPromptAnswer
        {
            internal override uint Size => NowVarStr.LengthOf(AccountId);

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteBrowserStr(AccountId);
            }
        }

        /// <summary>
        /// The answer to a prompt of a kind this library does not know, as its payload encodes it.
        /// </summary>
        public sealed record Other(byte[] Payload) : NowBrowserPromptAnswer
        {
            internal override uint Size => (uint)Payload.Length;

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.WriteBytes(Payload);
            }
        }

        /// <summary>
        /// Decodes the answer to a prompt of the given kind from a successful response's payload.
        ///
        /// A payload the kind requires for the decision must be present: every permission answer has
        /// one, and so does an allowed JavaScript prompt, HTTP sign-in, chooser or identity account
        /// prompt. Bytes after the fields the kind defines are ignored, as is a payload where the
        /// kind defines none. A kind this library does not know gives its payload as <see cref="Other"/>.
        /// </summary>
        public static NowBrowserPromptAnswer Deserialize(
            NowBrowserPromptKind kind,
            NowBrowserDecision decision,
            ArraySegment<byte> payload
        )
        {
            var required = kind == NowBrowserPromptKind.Permission
                || (decision == NowBrowserDecision.Allow
                    && kind is NowBrowserPromptKind.JsPrompt
                        or NowBrowserPromptKind.HttpAuth
                        or NowBrowserPromptKind.Chooser
                        or NowBrowserPromptKind.Identity);
            if (payload.Count == 0)
            {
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
                var scope = (NowBrowserScope)cursor.ReadUInt32Le();
                var count = cursor.ReadCount();
                var answers = new List<NowBrowserDecision>();
                for (var i = 0; i < count; i++)
                {
                    answers.Add(cursor.ReadDecision());
                }

                return new Permission(scope, answers);
            }

            if (!required)
            {
                var known = kind is >= NowBrowserPromptKind.Permission and <= NowBrowserPromptKind.AppInstall;
                return known ? None.Instance : new Other(payload.ToArray());
            }

            switch (kind)
            {
                case NowBrowserPromptKind.JsPrompt:
                    return new Text(cursor.ReadBrowserStr());
                case NowBrowserPromptKind.HttpAuth:
                    {
                        var username = cursor.ReadBrowserStr();
                        var password = cursor.ReadBrowserStr();
                        return new Credentials(username, password);
                    }
                case NowBrowserPromptKind.Chooser:
                    {
                        var count = cursor.ReadCount();
                        // In 64 bits, so that a large count does not wrap to a small size.
                        if ((ulong)count * 4 + 1 > (ulong)cursor.Remaining().Length)
                        {
                            throw new NowDecodeException(NowDecodeException.ErrorKind.NotEnoughBytes);
                        }

                        var items = new List<uint>();
                        for (var i = 0; i < count; i++)
                        {
                            items.Add(cursor.ReadUInt32Le());
                        }

                        return new Chooser(items, cursor.ReadByte());
                    }
                default:
                    return new Account(cursor.ReadBrowserStr());
            }
        }
    }
}