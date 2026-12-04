Requests and responses on the named pipe use the vocabulary of `policies/INTENT.md`, so that a request reads like the policy that decides it.

<a id="opt-ins"></a>
## Opt-ins

A request lists the opt-ins it asks for under `OptIns`, keyed exactly like a policy's `Grants` and `Forbids`, and a plain request has none.
An opt-in is asked for when its key is present, so a request never spells out the opt-ins it does not use.
`OptIns` is the only way to ask for an opt-in: installer arguments have their own key, and a custom parameter that would carry another opt-in makes the request unreadable, so that every opt-in a request uses is visible in `OptIns`.
A denial names an opt-in by the key the request used.

<a id="targeting"></a>
## Scope and elevation

Scope and elevation are request fields side by side, outside the opt-ins, because elevation is a targeting choice.
The elevation values are `NonElevated` and `Elevated`.
A request whose `Scope` is `Machine` and that asks to run non-elevated contradicts itself and is refused as a bad request rather than silently elevated.
A request that installs, updates or uninstalls machine-wide without saying so in `Scope`, through its manager's default or a custom parameter, and asks to run non-elevated is unreadable, so that the wire needs no knowledge of managers.
A request whose `Scope` is `User` and that asks to run elevated is refused as a bad request, and one that works for the user alone through its manager's default or a custom parameter and asks to run elevated is unreadable, because a run as administrator would write with administrator rights into folders that the user's non-elevated processes can change.
An elevated request without `Scope` runs machine-wide where its manager's command can say so, and is unreadable where it cannot, so that leaving `Scope` out never makes a run as administrator work for the user alone.

<a id="fields"></a>
## Fields

A request carries no field without an effect on what the broker runs, so that it stays close to what will actually happen: no pre-release flag, because pre-release comes from the version; no channel; and no source URL, because a source is identified by its name.

<a id="replacement"></a>
## Policy replacement

A policy that replaces the active policy with the same `Id` has a higher `Revision`, so that a stale push cannot silently undo a newer policy.
A policy with another `Id` may replace it.

<a id="bypass"></a>
## Bypass route

A bypass operation has a 2.0 route of its own, so that dropping the earlier routes does not drop remote package management, and so that its request is typed for what a remote operation may ask.
A bypass request is a 2.0 package request loosened only where remote use needs it: it may leave the source to the manager's default, and an uninstall names none, because the inventory DVLS selects from does not always name a package's source.
A bypass response carries no decision and no policy identity, because no policy decided it.
A bypass token authorizes exactly one operation: the broker runs the request the token binds, for the user it binds and never with another user's token, at most once, and a token that started an operation is used up even if the run fails or its response is lost.
A bypass token that has not started an operation stops authorizing one a short, bounded time after the Agent gives it, so that a token that leaks or is lost cannot start an operation later.
A rejected bypass request proves only that it started nothing.
This wire format defines the bypass route, its request, response and errors; how the Agent issues a bypass token and what it binds it to is the Agent's contract, which cites this one, so that the broker side can be built and tested from this repository alone.

<a id="encodings"></a>
## Encodings

Every endpoint has a 2.0 path under `/v2/`, and the path alone selects the encoding, so the routes of the earlier encoding stay a separate block the broker can drop.
A 2.0 request or response carries no version or kind field, because the path already says both.
A response uses the encoding of the request it answers, so a client that speaks 2.0 holds no code for the earlier encoding.
A 2.0 client does not work with a broker that knows only the earlier encoding, and that is accepted for this migration.
