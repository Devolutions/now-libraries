# Coverage: request reading

Cases in `evaluation/reading-*.json` for how a request is read: its input bounds, when it is unreadable, its properties, package identity, versions, each manager's reading, the install location check and the missing version check.
Every section cited below is in `policies/CONTRACT.policy.md`.

## How a property is observed

A property shows only through a decision, so most cases use an observer policy.

- Scope, architecture and elevation: one Allow rule per value plus a catch-all `allow-any`.
  The decision's rule list names the value, and only `allow-any` applies when the property is unknown.
- Package names: the same request against an Allow-only policy and a Deny-plus-catch-all policy, as the `-allow` and `-deny` pair of each `read-identity-*` case.
  Match gives (Allow, DenyRule), no match gives (DefaultDeny, Allow), and unknown gives (DefaultDeny, DenyRule).
- Version comparisons: an Allow rule with `Minimum` and one with `Maximum`, both set to the same bound.
  Equal satisfies both, higher only `Minimum`, lower only `Maximum`, and a value that is not a version neither.
- Readability: a catch-all Allow rule granting what the request uses, so an unreadable request is the only way to a Deny.

Every request is well-formed under `policies/CONTRACT.wire.md` §package-request, and is otherwise readable, in the validity window, passes the install location check, has a concrete version where its manager can pin one, and comes from a trusted source (`AnySource` for every manager unless the case tests trust).

## Coverage by section

### §request-input

`reading-input.json`: the largest and smallest well-formed values of each member, which stay readable: `read-input-source-name-*`, `read-input-package-id-*`, `read-input-package-version-*`, `read-input-install-location-2048-bytes`, `read-input-custom-parameter*`, `read-input-pre-command-*`, `read-input-post-command-*`, `read-input-kill-*`, and one value of each enumeration.
Requests that are not well-formed are not cases, since a runner rejects them (README, Request).

### §reading

- The broker builds no command for the manager: `read-request-no-command-*`, control `read-request-built-manager`.
- Custom parameters through a manager whose reading accepts none: `read-<manager>-custom-parameters-unreadable` in `reading-managers.json`, controls `read-<manager>-plain`.
- Installer arguments through every manager but WinGet: `read-<manager>-installer-arguments-unreadable`, though the policy grants them, controls `read-<manager>-plain` and `read-winget-installer-arguments-*-granted`.
- A custom parameter that would ask for another opt-in or change the source: the `read-winget-*` and `read-scoop-*` cases with a WinGet table row or the Scoop `s` row, decision `UnreadableRequest`, and `read-winget-source-*`, `read-winget-manifest-*`, controls `read-winget-*-wrong-case`, `read-winget-source-after-terminator`, `read-winget-source-as-option-value`.
- Opt-in use is key presence: `read-winget-interactive-opt-in` uses `Interactive`, and `read-request-empty-opt-ins` with `OptIns` `{}` uses none.
- A `Machine` scope with `Scope` absent and `NonElevated`, on every operation: `read-winget-scope-machine-nonelevated-{install,update,uninstall}` and Chocolatey's default `read-scope-machine-default-nonelevated-{install,update,uninstall}`, each against an `Elevated` control.
- A scope a custom parameter makes unknown, whatever the elevation: with `NonElevated`, `read-winget-scope-unknown-nonelevated-{install,update,uninstall}`, `read-winget-scope-missing-value-nonelevated`, `read-winget-scope-twice-nonelevated`, `read-winget-scope-user-field-machine-parameter-nonelevated` and `read-request-scope-field-and-parameter`, against the readable `read-winget-scope-user{,-update,-uninstall}` and `read-request-scope-from-field`; with `Elevated`, `read-winget-scope-{other-value,missing-value,attached-empty}`, `read-winget-scope-unknown-elevated-{update,uninstall}`, `read-request-scope-two-parameters-{same,different}` and `read-request-scope-field-and-parameter-{elevated,different-elevated}`, against the readable `read-winget-scope-machine{,-elevated-update,-elevated-uninstall}`, `read-winget-scope-attached` and `read-input-scope-machine`.
  A scope unknown without a custom parameter stays readable when `Elevation` is `NonElevated`, whatever `Scope`: `read-winget-scope-not-set{,-update,-uninstall}`, `read-winget-no-effect-parameter`, `read-scope-unknown-{pip,powershell}-uninstall-nonelevated`, `read-{powershell,powershell7}-scope-uninstall-absent`, and with a `Scope` member, which a PowerShell Uninstall does not read the scope from, `read-powershell-scope-uninstall-user` and `read-elevation-powershell-uninstall-user`.
- A scope that the manager's reading leaves unknown without a custom parameter makes an `Elevated` request unreadable, whatever its `Scope` member: a PowerShell Uninstall.
  Without `Scope`: `read-powershell-scope-uninstall-absent-elevated`, against the readable `NonElevated` `read-powershell-scope-uninstall-absent` and the PowerShell7 request that differs in the manager only, `read-powershell7-scope-uninstall-absent-elevated`.
  With `Scope` `Machine`, the only well-formed `Elevated` spelling: `read-powershell-scope-uninstall-machine`, against the PowerShell7 request that differs in the manager only, `read-powershell7-scope-uninstall-machine`, and the Update and Install that differ in the operation only, apart from the `Package.Version` that an Install or Update needs (§missing-version), `read-powershell-scope-{update,install}-machine`.
  The `NonElevated` requests with `Scope` `User` stay readable: `read-powershell-scope-uninstall-user`, `read-elevation-powershell-uninstall-user`.
  No other manager has a readable `Elevated` request with such a scope: Pip, Scoop, Vcpkg, Npm, Bun and Cargo build no command for an `Elevated` request, WinGet, Dotnet and Chocolatey read a scope for it, and PowerShell7 reads one for an `Elevated` Uninstall only, since an `Elevated` PowerShell7 Install or Update is unreadable.
- A `Machine` scope when `Scope` is absent and `Elevated`, where the manager's reading states that the broker makes the command machine-wide.
  Each observer lists the `Machine` rule and not the `User` rule.
  WinGet with no custom parameter naming `--scope`: `read-winget-scope-not-set-elevated-{install,update,uninstall}`, each against the `NonElevated` twin whose scope is unknown, `read-winget-scope-not-set{,-update,-uninstall}`, and `read-winget-scope-not-set-elevated-no-parameters`, which has no custom parameter.
  WinGet with a `--scope` element that names no option: after an element that is exactly `--`, `read-winget-scope-not-set-elevated-after-terminator`, against `read-winget-scope-user-elevated-install`, which has the same parameters without the `--`; as the value of `--architecture`, `read-winget-scope-not-set-elevated-scope-as-value`, against `read-winget-scope-missing-value`.
  WinGet whose last custom parameter is an option that takes a value: `read-winget-scope-not-set-elevated-value-option-last`, which shows that the option does not take the broker's `--scope` as its value.
  PowerShell Install and Update, whose `Elevated` request with `Source.Name` `PSGallery` is readable: `read-powershell-scope-{install,update}-absent-elevated`, against `read-powershell-scope-{install,update}-absent` and `read-powershell-scope-{install,update}-machine`.
  An `Elevated` PowerShell7 Install or Update is unreadable, so none reads a scope for it: see §manager-powershell.
  A PowerShell7 Uninstall: `read-powershell7-scope-uninstall-absent-elevated`, against `read-powershell7-scope-uninstall-absent` and `read-powershell7-scope-uninstall-machine`.
- The scope of a PowerShell7 Uninstall that has a `Scope` member is that member, for both well-formed pairs: `read-powershell7-scope-uninstall-machine` with `Elevated` and `read-powershell7-scope-uninstall-user` with `NonElevated`.
  Each has the PowerShell request that differs in the manager only as its control, `read-powershell-scope-uninstall-{machine,user}`, whose scope is unknown, so that the first is unreadable with `Elevated` and the second readable with `NonElevated`, and the PowerShell7 request without `Scope`, `read-powershell7-scope-uninstall-absent-elevated` and `read-powershell7-scope-uninstall-absent`, which reads the scope another way.
- The `Scope` member sets the scope of a WinGet request that has custom parameters when none of them names `--scope` as an option, for both well-formed pairs, `Machine` with `Elevated` and `User` with `NonElevated`: `read-winget-scope-field-{machine-elevated,user-nonelevated}-*`.
  The baseline is `-no-effect-parameter`, and `-missing-value`, whose `--scope` names the option without a value and so makes the scope unknown, is unreadable.
  A `--scope` after an element that is exactly `--`, `-after-terminator`, and a `--scope` that is the value of `--architecture`, `-scope-as-value`, name no option, so the scope stays the `Scope` member and the request stays readable; their controls are `read-request-scope-field-and-parameter-different-elevated` and `read-winget-scope-user-field-machine-parameter-nonelevated` for the terminator, and `-missing-value` for the value.
  A last custom parameter that is a value-taking option, `-value-option-last`, takes no value and leaves the scope as it is, with its architecture unknown, which the observer does not test.
  `read-winget-scope-field-machine-elevated-after-terminator-{update,uninstall}` show the terminator on the other operations.
  A `--` that is the value of `--architecture` does not end the options, so a `--scope` after it names the option and the request is unreadable: `read-winget-scope-field-machine-elevated-terminator-as-value`, against `read-winget-scope-field-machine-elevated-after-terminator`.
- A `User` scope with `Scope` absent and `Elevated`, on every operation: through Dotnet's default scope, `read-dotnet-scope-{install,update,uninstall}-absent-elevated`, against `read-dotnet-plain` and `read-dotnet-scope-{update,uninstall}-absent`; through a custom parameter, `read-winget-scope-user-elevated-{install,update,uninstall}` and `read-winget-scope-attached-any-case-user-elevated`, against the `NonElevated` `read-winget-scope-user{,-update,-uninstall}` and `read-winget-scope-attached-any-case-user`, and the `Machine` `read-winget-scope-machine{,-elevated-update,-elevated-uninstall}` and `read-winget-scope-attached-any-case-machine`.
- A version through a manager that cannot pin one: `read-scoop-version-unreadable*`, `read-vcpkg-version-unreadable`.
- A WinGet or Dotnet `Package.Id` that starts with `-`: `read-request-id-leading-hyphen-{winget,dotnet,dotnet-uninstall}`, controls `read-request-id-inner-hyphen-*`; another manager is not bound by the rule: `read-request-id-leading-hyphen-powershell`.
- U+0000, U+000A, U+000D in a custom parameter, installer arguments or `Source.Name`: `read-request-custom-parameter-{nul,line-feed,carriage-return}`, `read-winget-installer-arguments-{nul,line-feed,carriage-return}`, `read-request-source-name-{nul,line-feed,carriage-return}`, controls with U+0009.
- `Source.Name` with leading or trailing `White_Space`, or any `Default_Ignorable_Code_Point`: `read-request-source-name-leading-*`, `-trailing-*`, `-ignorable-*`, controls `read-request-source-name-inner-*`.
  The sampled code points include U+180E, U+200B and U+FEFF, which are ignorable but not `White_Space` in Unicode 16.0.0.
- Elements are neither split nor joined: `read-request-custom-parameter-not-split`, `read-request-custom-parameter-not-joined`.
- A custom parameter that starts with `-` and whose option name has a code point above U+007F: `read-winget-non-ascii-option-name`, `read-scoop-parameter-non-ascii-option-name`, `read-scoop-parameter-non-ascii-short-option`, controls `read-winget-ascii-unlisted-option`, `read-scoop-parameter-ascii-option-name`; such a code point after `=` or in an element that is not an option leaves the request readable: `read-winget-non-ascii-after-equals`, `read-scoop-parameter-non-ascii-after-equals`, `read-winget-non-ascii-not-option`.
- A pattern matches one element, and an option's value is a custom parameter: `read-request-pattern-*`, `read-request-option-value-*`.
- A property set by a field and a custom parameter, or by two custom parameters, is unknown: `read-request-architecture-*` observe an unknown architecture; a scope set so makes the request unreadable, as `read-request-scope-field-and-parameter*` and `read-request-scope-two-parameters-*` show against `read-request-scope-from-field`, `read-input-scope-machine` and `read-winget-scope-machine`.

### §request-properties

- Elevation, read from `Elevation` and never unknown: `read-elevation-*`, and next to an unknown scope `read-elevation-powershell-uninstall-user`, whose `Elevated` twin is unreadable, so a `NonElevated` request shows it.
- Operation: `read-operation-*`.
- Source: `read-scoop-*` trust cases and `read-identity-npm-*-source-*`; the source of an Update is its `Source.Name` under every manager: `read-{scoop,powershell,powershell7,vcpkg}-update-source-selector-{allow,other-allow,deny,same-deny}`, `read-{scoop,powershell,powershell7,vcpkg}-update-trusted-named-source` against `read-{scoop,powershell,powershell7,vcpkg}-update-untrusted-other-source`; an Uninstall, which `AnySource` selects under every manager: `read-{winget,pip,npm,bun,cargo,vcpkg,chocolatey,dotnet,scoop,powershell,powershell7}-uninstall-any-source-allow`.
- Scope and architecture: see §managers.

### §package-identity

- Default reading, `name@version` split at the last `@` that is not first, canonical lowercase, pattern canonicalization: `read-identity-default-*`, under Dotnet.
- An identifier that names itself is not split at `@`: `read-identity-{winget,powershell,powershell7}-at-whole-*`, controls `read-identity-{winget,powershell,powershell7}-at-not-split-*`.
- The packages a command rebuilds or removes beside the named one are not package names of the request, so a Deny rule naming another port does not apply: `read-vcpkg-{update,uninstall}-deny-other-port-not-applicable`, controls `read-vcpkg-{update,uninstall}-packages-same-deny`.
- A match only when case is ignored is unknown, including a pattern with U+017F that matches only under simple uppercase: `read-identity-default-unicode-case-only-*`, `read-identity-npm-case-only-mismatch-*`.
- Every name versus some names (`Packages` matches, is unknown, or does not match): `read-identity-npm-alias-*`.

### §version-scheme

`reading-version.json`.

- Numeric components, leading zeros, missing trailing zeros, `v` and `V`, build metadata, components beyond 64 bits: `read-version-*` with Winget requests, and Dotnet requests where the case needs a version Npm would not read as concrete.
- Strings that are not versions give an unknown condition: `read-version-not-a-version-*`.
- Pre-release precedence per Semantic Versioning 2.0.0, including ASCII order and numeric identifiers beyond 64 bits: `read-version-pre-release-*` with Npm requests, and Dotnet requests for `v` and a fourth component: `read-version-pre-release-equal-{v-prefix,fourth-zero}`.
- Pre-release status, and none under Winget: `read-version-pre-release-excluded`, `read-version-release-not-excluded`, `read-version-build-metadata-not-pre-release`, `read-version-winget-never-pre-release`, `read-version-pre-release-satisfies-without-exclude`.
- Comparisons use the pre-release under Winget too: `read-version-winget-pre-release-below-release`, `read-version-winget-release-above-pre-release`, `read-version-winget-pre-release-order`, control `read-version-winget-pre-release-equal`.

### §managers

- Unbuilt managers: `read-request-no-command-*`.
- Defaults: no custom parameters (`read-<manager>-custom-parameters-unreadable`), no installer arguments (`read-<manager>-installer-arguments-unreadable`), scope from `Scope` and `User` when absent (`read-scope-default-*`), architecture from `Package.Architecture` and unknown when absent (`read-architecture-default-*`, `read-architecture-unknown-matches-deny`).
- Default version characters on Install and Update, not Uninstall: `read-version-characters-{leading-hyphen,slash,update,uninstall,allowed}`; characters a reading adds, each against a reading that does not add it: `read-version-characters-{tilde-npm,tilde-winget,equals-cargo,equals-npm,range-dotnet,range-powershell7,range-powershell}`.
- The only source name compared ignoring ASCII case, and not under full Unicode case: `read-{npm,bun,cargo,pip,dotnet}-source-*`, including `read-cargo-source-long-s` and `read-pip-source-dotless-i`.
- The source of an Update is its `Source.Name` under every manager, including those that update from a recorded source: see §manager-scoop, §manager-vcpkg and §manager-powershell below.
- The source of an Uninstall is unknown under every manager, WinGet included; a valid selection naming a source lists operations without `Uninstall` (§selection), so only `AnySource`, which also meets a known source, can meet an Uninstall, and no case observes the unknown source (see Deliberately unchecked); an `AnySource` Allow rule allows an Uninstall under every manager: `read-{winget,pip,npm,bun,cargo,vcpkg,chocolatey,dotnet,scoop,powershell,powershell7}-uninstall-any-source-allow`; the known Install sources: `read-{winget,pip,npm,bun,cargo,vcpkg,scoop,powershell,powershell7}-install-source-selector-{allow,deny}`, `read-{chocolatey,dotnet}-install-source-selector-deny`.
- Plain source names: `read-winget-source-name-*` and `read-powershell*-source-*`; `read-winget-source-name-not-plain-uninstall` and `read-chocolatey-uninstall-source-not-plain` show the rule on an Uninstall.
- Batch characters, each of the eight: `read-winget-custom-parameter-batch-*`, `read-winget-location-batch-*`, `read-winget-installer-arguments-batch-*` (and `-batch-uninstall`), `read-winget-id-batch-percent`, `read-cargo-location-batch-percent`, controls `read-winget-location-plain-path` and `read-cargo-location-plain`.

### §manager-winget

`reading-winget.json`.

- Each table row: `read-winget-location*`, `read-winget-scope-*`, `read-winget-architecture-*`, `read-winget-interactive-*`, `read-winget-override*`, `read-winget-custom`, `read-winget-ignore-security-hash`, `read-winget-force*`, `read-winget-no-upgrade`, `read-winget-uninstall-previous`, `read-winget-version-*`, `read-winget-source-*`, `read-winget-manifest-*`.
- Long options ignore ASCII case and short options do not: the `-any-case` and `-wrong-case` cases.
- Option names: `read-winget-long-option-*`, `read-winget-triple-hyphen`, `read-winget-single-hyphen`, `read-winget-short-o-not-listed`.
- The `--` terminator: `read-winget-terminator-*`, `read-winget-location-after-terminator`, `read-winget-source-after-terminator`, `read-winget-scope-terminator-stops-second`.
- `--` taken as an option's value, which then ends nothing: `read-winget-override-value-terminator`.
- Short-option clusters: `read-winget-cluster-*`, `read-winget-location-in-cluster`, `read-winget-source-in-cluster`, `read-winget-architecture-in-cluster*`.
- A value taken from the next element, which is then not an option: `read-winget-override-value-not-option`, `read-winget-attached-value-frees-next`, `read-winget-source-as-option-value`.
- A missing value at the end: the `-missing-value` cases.
- Installer arguments: `Append` and `Replace`, granted and not, on Install and Uninstall: `read-winget-installer-arguments-{append,replace,uninstall}-{granted,ungranted}`; they are not custom parameters: `read-winget-installer-arguments-not-custom-parameter`.
- Scope unknown when `Scope` is absent, no custom parameter names `--scope` and `Elevation` is `NonElevated`: `read-winget-scope-not-set{,-update,-uninstall}`, `read-scope-unknown-matches-deny`; `Machine` when `Elevation` is `Elevated`, and after an element that is exactly `--` a `--scope` names no option: see §reading.
- `--dependency-source` in any case, attached or not, on every operation: `read-winget-dependency-source*`, control `read-winget-dependency-sources-not-listed`.
- `--all`, `--recurse` and `-r` on an Update, also in a cluster and in another case for the long options: `read-winget-{all,recurse,short-r,cluster-r,all-any-case}-update`, controls `read-winget-short-r-wrong-case-update` and the same options on Install and Uninstall, `read-winget-{all,recurse,short-r}-install`, `read-winget-all-uninstall`.
- An identifier names itself, keeps its case and selects no version: `read-identity-winget-at-*`, `read-missing-version-winget-at-id-concrete`; a pattern matching it only ignoring case, with and without `*`, is unknown: `read-identity-winget-case-other-*`, `read-identity-winget-wildcard-other-case-*`, controls `read-identity-winget-case-exact-*`, `read-identity-winget-wildcard-exact-*`.

### §manager-scoop

`reading-scoop.json`.

- The custom parameter rules: `--skip-hash-check` and the `s` cluster, `--arch` and the `a` cluster, `--global`, `--all`, `g` in a cluster, `--`, `--%`, an element not starting with `-`, `White_Space`, a code point above U+007F in a short cluster, after `=` too: `read-scoop-skip-hash-check*`, `read-scoop-short-*`, `read-scoop-cluster-*`, `read-scoop-architecture-*`, `read-scoop-parameter-*`, `read-scoop-no-hyphen`, against `read-scoop-parameter-short-q` and the other readable `read-scoop-parameter-*` cases, which include each example the section gives; `read-scoop-parameter-options-end` against `read-scoop-parameter-options-end-suffixed`, and `read-scoop-parameter-short-non-ascii-after-equals` against `read-scoop-parameter-short-q-value-x`.
- Option names in any ASCII case, a long option's name ending at the first `=`, longer names with the same prefix, a cluster with a later `-`: `read-scoop-*-upper*`, `-attached`, `-longer-name`, `read-scoop-parameter-long-value-s`, `read-scoop-cluster-hyphen-inside`.
- Every character of a short cluster after its `-`, `=` and what follows included, is an option name: `read-scoop-parameter-short-q-value-{s,a,g}`, `read-scoop-cluster-s-after-equals`, `read-scoop-parameter-short-value-contains-g`, control `read-scoop-parameter-short-q-value-x`.
- The broker builds no command: `read-scoop-elevated-unreadable`, `read-scoop-{update,uninstall}-architecture-unreadable`, `read-scoop-install-architecture-neutral-unreadable`, `read-scoop-id-brackets-unreadable`, `read-scoop-id-leading-hyphen-unreadable`, and the refused opt-ins in `eval-carriage.json`.
- Bucket sources: `read-scoop-bucket-app` against an id ending with `.json` in either case, with `/`, with `@`, a bucket name with `:`, and a trailing `.` on the bucket or the id, including `..`: `read-scoop-bucket-*`, `read-scoop-id-*`, `read-scoop-source-trailing-dot`.
- Manifest sources: readable only as an `http://` or `https://` URL equal to `Package.Id` with exact characters: `read-scoop-manifest-{http-equal,scheme-upper-equal}`, `read-scoop-manifest-url-any-source`, against `read-scoop-manifest-url-id-{differs,only,differs-in-case}`, `read-scoop-manifest-{ftp-equal,ftp-other-id,leading-slash-equal,unc-source}`, `read-scoop-local-path-named`.
- A `Source` selector compares a manifest source exactly, and is unknown when only case differs, in a rule and in `TrustedSources`: `read-scoop-manifest-selector-*`, `read-scoop-manifest-trusted-*`, `read-scoop-manifest-url-named*`.
- A manifest id names itself, keeps its case and selects no version: `read-scoop-manifest-packages-*`; a bucket app name is lowercase: `read-scoop-bucket-app-case-folded`.
- A manifest id containing `@` is unreadable, after a path or as user information before the host: `read-scoop-manifest-id-at-version`, `read-scoop-manifest-id-at-userinfo`, control `read-scoop-manifest-id-without-at`.
- An Install whose `Package.Id` starts with `http://` or `https://` in any ASCII case is unreadable when it contains `%` or `#`, when its host part, after its first `://` and before the next `/` or its end, is empty, contains `:`, ends with `.` or has a last `.`-separated label starting with an ASCII digit, or when a segment after the host part is `.` or `..`: `read-scoop-manifest-percent-{in-path,in-host,not-encoding}`, `read-scoop-manifest-fragment`, `read-scoop-manifest-{port,empty-port,port-http,port-scheme-upper}`, `read-scoop-manifest-{empty-host,host-trailing-dot}`, `read-scoop-manifest-host-numeric-{ipv4,integer,hex,scheme-upper,no-path}`, `read-scoop-manifest-host-last-label-digit-first`, `read-scoop-manifest-segment-{dot,dot-dot}`, controls `read-scoop-manifest-{id-without-at,http-equal,scheme-upper-equal}`; the host part running to the end of the text, `read-scoop-manifest-port-at-end`, control `read-scoop-manifest-no-path`.
- Near misses that stay readable: a `:` after the host part, `read-scoop-manifest-colon-in-path`; a segment after the host part ending with `.`, `read-scoop-manifest-segment-trailing-dot`; `..` inside the host part, `read-scoop-manifest-host-double-dot`; segments `.x` and `x..y`, `read-scoop-manifest-segment-{dot-prefix,dots-inside}`; a digit in a label other than the last, `read-scoop-manifest-host-digit-inner-label`; a last label starting with a letter after labels starting with digits, `read-scoop-manifest-host-last-label-letter-after-digits`; a last label with a digit after its first character, `read-scoop-manifest-host-last-label-letter-then-digit`; a numeric segment after the host part, `read-scoop-manifest-numeric-segment-after-host`; a second `://` after the host part, `read-scoop-manifest-host-after-first-scheme`.
- An Update or Uninstall whose source or id is a manifest source is unreadable: `read-scoop-manifest-{update,uninstall}-unreadable`, `read-scoop-manifest-id-only-{update,uninstall}-unreadable`.
- The source of an Update is its `Source.Name`, although Scoop updates from the recorded bucket: a `Source` selector naming it matches and one naming another bucket does not, in an Allow rule, a Deny rule and `TrustedSources`: `read-scoop-update-source-selector-{allow,other-allow,deny,same-deny}`, `read-scoop-update-trusted-named-source`, `read-scoop-update-untrusted-other-source`; `AnySource` matches: `read-scoop-update-any-source-allow`.
- A custom parameter that is exactly `-`: `read-scoop-parameter-single-hyphen`, control `read-scoop-parameter-short-q`.

### §manager-vcpkg, §manager-npm, §manager-bun, §manager-cargo, §manager-pip, §manager-dotnet, §manager-chocolatey, §manager-powershell

`reading-managers.json` and the manager cases of `reading-identity.json` and `reading-missing-version.json`.
Each bullet the section lists under "builds no command" has a case and a readable control in `reading-managers.json`; the refused opt-ins are in `eval-carriage.json`.
The `Elevated` bullet of Scoop, Vcpkg, Npm, Bun, Cargo and Pip is shown with `Scope` `Machine`, so that no other rule makes the request unreadable: `read-{scoop,vcpkg,npm,bun,cargo,pip}-elevated-unreadable`, whose control is the manager's `-plain` case, `NonElevated` and without `Scope` because `Scope` `Machine` with `NonElevated` is not well-formed.

- Vcpkg: triplet sources, port specs with features and a triplet equal to `Source.Name` with exact characters, port and feature characters: `read-vcpkg-*`; the architecture by the prefix of `Source.Name` on every operation, with `Package.Architecture` unreadable: `read-vcpkg-architecture-*`, `read-vcpkg-{install,update,uninstall}-architectures-*`; version unreadable; the name is the port on every operation: `read-identity-vcpkg-*`, `read-vcpkg-{install,update,uninstall}-packages-*`, `read-vcpkg-{update,uninstall}-no-packages-allow`; the ports rebuilt or removed beside it are not package names: `read-vcpkg-{update,uninstall}-deny-other-port-not-applicable`; the source of an Update is its triplet: `read-vcpkg-update-source-selector-{allow,other-allow,deny,same-deny}`, `read-vcpkg-update-any-source-allow`, `read-vcpkg-update-trusted-named-source`, `read-vcpkg-update-untrusted-other-source`, against the Install cases `read-vcpkg-install-source-selector-{allow,deny}`, `read-vcpkg-install-trusted-named-source`.
- Npm: registry names, aliases with and without version, other identifiers unreadable, case kept, `Neutral` architecture, version ranges, `%` in an id, U+0000 and U+000A in an Uninstall version: `read-npm-*`, `read-identity-npm-*`.
  Identifiers that select the version on Install and Update are unreadable or concrete as `reading-missing-version.json` shows: `read-missing-version-npm-*`.
- Bun: the Npm reading, source `Bun`, a version that is a Semantic Versioning 2.0.0 version on every operation: `read-bun-*`, `read-identity-bun-*`, `read-missing-version-bun-*`.
- Cargo: `_` to `-`, source, `Neutral` architecture, id length 64 and 65 bytes, `+` and a leading `-`, refused opt-ins, an Uninstall version: `read-cargo-*`, `read-identity-cargo-*`.
- Pip: PEP 503 names and the Pip id and version rules, source, `Neutral` architecture, an Uninstall version, unknown uninstall scope: `read-pip-*`, `read-identity-pip-*`.
- Dotnet: `Machine` scope, the default `User` scope with `Elevated`, an Uninstall architecture, the only Install source `nuget.org`: `read-dotnet-*`; the default identifier reading: `read-identity-default-*`, `read-missing-version-dotnet-identifier-selects*`.
- Chocolatey: `Machine` scope by default, architecture, id length and characters, `.config` and `.nupkg` suffixes, `all`, a source that is not plain on Install only: `read-chocolatey-*`.
  An Install or Update whose `Source.Name` names an alternative source is unreadable, shown with `Elevated` and `Scope` absent, since `NonElevated` has no readable control (see Deliberately unchecked): `read-chocolatey-source-alternative-{cygwin,python,ruby,webpi,windowsfeature,windowsfeatures}` for each listed name, `-case-*` for other ASCII cases, `-digit-{zero,one}`, `-digits-{several,leading-zeros,all-ten}` for digits, against `read-chocolatey-plain`, and `-update-{python,digits}` on an Update, against `read-chocolatey-source-alternative-near-miss-update-pythons`.
  The names that only resemble one stay readable: `read-chocolatey-source-alternative-near-miss-*`, with `pythons`, `cygwin-mirror`, `my-python`, `python 3`, `1a`, `v1`, `1.0`, `1 2` and `normal`, and `-near-miss-update-pythons` on an Update.
  The spellings that the rule leaves to other rules are unreadable under Chocolatey, each against `read-chocolatey-plain`: `read-chocolatey-source-alternative-spelling-{sign-plus-digit,sign-minus-digit,list-comma,list-comma-space,dotless-i}` with `+3`, `-3`, `ruby,python`, `ruby, python` and `cygwın` (U+0131) under the plain source name rule, `-spelling-{trailing-space-name,trailing-space-digit}` with `python ` and `3 ` under §reading, and `-spelling-leading-space-name` with ` python` under both.
  An Uninstall with such a name stays readable, since the rule names an Install or Update: `read-chocolatey-source-alternative-uninstall-{python,digits}`, against `read-chocolatey-uninstall-plain`.
- Chocolatey and Dotnet: an `AnySource` Allow rule allows an Uninstall, `read-{chocolatey,dotnet}-uninstall-any-source-allow`, and a `Source` selector meets the known source of an Install, `read-{chocolatey,dotnet}-install-source-selector-deny`.
- PowerShell and PowerShell7: source name characters, `[` and `]` in an id, `Neutral` architecture always, the scope without `Scope`: `User` with `NonElevated` on Install and Update, `Machine` with `Elevated` on a PowerShell Install and Update and on a PowerShell7 Uninstall, unknown for a `NonElevated` Uninstall, and unreadable for a PowerShell Uninstall with `Elevated`; the scope of an Uninstall with `Scope`: that member under PowerShell7, and unknown under PowerShell, so that a PowerShell Uninstall with `Elevated` is unreadable whatever `Scope`: `read-{powershell,powershell7}-scope-*`; an identifier names itself and selects no version: `read-identity-{powershell,powershell7}-at-*`, `read-missing-version-{powershell,powershell7}-at-id-concrete`.
- An `Elevated` Install or Update under PowerShell7 is unreadable whatever `Scope` and `Source.Name`: `read-powershell7-scope-{install,update}-{absent-elevated,machine}`, which are the two well-formed spellings of an `Elevated` request, `Scope` absent and `Machine`.
  Each is against the `NonElevated` request that differs in `Elevation` and in `Scope` only as far as well-formedness forces, since `Machine` needs `Elevated`, `read-powershell7-scope-{install,update}-absent`, against the PowerShell request that differs in the manager only, `read-powershell-scope-{install,update}-absent-elevated` and `read-powershell-scope-{install,update}-machine`, and against the Uninstall that differs in the operation only, apart from the `Package.Version` that an Install or Update needs (§missing-version), and is readable because the rule covers an Install or Update and not an Uninstall, `read-powershell7-scope-uninstall-{absent-elevated,machine}`.
  So no readable PowerShell7 Install or Update has the scope `Machine`, and the scope `Machine` of a PowerShell7 request shows only through an Uninstall.
- An `Elevated` Install or Update under PowerShell is unreadable when `Source.Name` does not equal `PSGallery` ignoring ASCII case: `read-powershell-{install,update}-elevated-source-other`, with `Internal`, and `read-powershell-{install,update}-elevated-source-psgallery-with-{suffix,prefix}`, with `PSGallery2` and `MyPSGallery`, which are plain source names that differ from `PSGallery` by more than case.
  Each is against the readable `Elevated` request that differs in `Source.Name` only, `read-powershell-{install,update}-elevated-source-psgallery`, and `read-powershell-{install,update}-elevated-source-other` is also against the `NonElevated` request that differs in `Elevation` only, `read-powershell-{install,update}-nonelevated-source-other`.
  The rule has no condition on `Scope`: `read-powershell-{install,update}-elevated-scope-machine-source-other`, with `Scope` `Machine`, is unreadable too, against `read-powershell-{install,update}-elevated-scope-machine-source-psgallery`, which differs in `Source.Name` only and is readable, and against `read-powershell-{install,update}-elevated-source-other`, which differs in the `Scope` member only.
  A name that differs from `PSGallery` only in ASCII case stays readable: `read-powershell-{install,update}-elevated-source-psgallery-lower-case`.
  The readable requests show their scope `Machine` and their known source through an observer policy with a `Source` selector naming `PSGallery`: `read-powershell-{install,update}-elevated-source-{psgallery,psgallery-lower-case}`, against the `NonElevated` `read-powershell-{install,update}-nonelevated-source-{psgallery,other}`, whose scope is `User` and which are readable with any plain source name.
  A source name that differs from `PSGallery` by a non-ASCII case fold, such as U+017F in place of `S`, is not a plain source name and is unreadable for that reason already, so no case isolates the rule from it; the `read-powershell-source-non-ascii` case shows the plain-name rule.
- The source of an Update under PowerShell, which updates from the recorded repository, and PowerShell7 is its `Source.Name`: `read-{powershell,powershell7}-update-source-selector-{allow,other-allow,deny,same-deny}`, `read-{powershell,powershell7}-update-trusted-named-source`, `read-{powershell,powershell7}-update-untrusted-other-source`, `read-{powershell,powershell7}-update-any-source-allow`, against the Install cases `read-{powershell,powershell7}-install-*`; in an `Except` entry, `read-powershell-update-{allow,deny}-except-source`, `read-powershell-update-deny-except-other-source`; the unknown source of an Uninstall: `read-{powershell,powershell7}-uninstall-any-source-allow`.

### §install-location

`reading-location.json`: the grammar (`read-location-plain-*`, `read-location-not-plain-*`), normalization and pattern normalization (`read-location-normalized-*`, `read-location-pattern-*`, `read-location-drive-root-*`), Unicode simple case (`read-location-unicode-*`), and the check applying whatever the rules say (`read-location-check-before-rules`).
The check reads only `OptIns.CustomInstallLocation.Path`: a Scoop custom parameter holding a relative path is not a location, `read-location-parameter-not-read` against `read-location-not-plain-relative-powershell`; a WinGet location option is unreadable, `read-location-one-from-parameter`.
Winget's own location cases are in `reading-winget.json`.

- A space is only U+0020, so other white space starts or ends a segment freely: `read-location-plain-segment-leading-no-break-space`, `read-location-plain-segment-trailing-no-break-space`, `read-location-plain-segment-trailing-ideographic-space`, against `read-location-not-plain-segment-leading-space` and `read-location-not-plain-segment-trailing-space`.
- Repeated separators right after the drive: `read-location-plain-repeated-after-drive`, `read-location-normalized-repeated-after-drive`, `read-location-drive-root-repeated-separators`.
- Characters a batch file cannot pass go through PowerShell, whose reading has no batch rule: `read-location-not-plain-{quote,less-than,greater-than,pipe}`, control `read-location-plain-powershell`.

### §missing-version

`reading-missing-version.json`: concrete and missing versions per manager, ranges under Npm, Cargo and Dotnet, versions selected by the identifier, uninstalls never missing, Scoop and Vcpkg never missing with an unknown version, and the check applying whatever the rules say.

- Npm versions are concrete only as Semantic Versioning 2.0.0 versions: `read-missing-version-npm-*`, including `read-missing-version-npm-four-components-not-semver` and `read-missing-version-npm-upper-v-prefix`; Dotnet reads `v1.2.3` and `1.2.3.4` as concrete: `read-missing-version-dotnet-{v-prefix,four-components}`.
- Pip versions are concrete only as ASCII-digit release components: `read-missing-version-pip-three-components` against `read-missing-version-pip-{post-release-hyphen,post-release,release-candidate,epoch,local,update-post-release-hyphen}` and `read-pip-version-{leading-hyphen,epoch}`.

- An Npm Update with a range and with three components: `read-missing-version-npm-update-range`, `read-missing-version-npm-update-three-components`.
- PowerShell7 resolves anything but a version as a range: versions `read-missing-version-powershell7-{two-components,three-components,one-component,pre-release,update-concrete}`; a range, a wildcard or no version on Install and Update `read-missing-version-powershell7-{range,wildcard,absent,update-range,update-absent}`; an Uninstall never missing `read-missing-version-powershell7-uninstall-{absent,range}`.

## Verified by review only

- §reading: the broker runs the command whose reading it evaluated, and a change to how it builds commands changes the contract.
  These bind the broker, not the evaluator's decision.
- §reading: a manager's reading leaves unknown no scope that the command fixes without a custom parameter.
  This binds how a reading is written, not a decision; the cases show the scope each manager's reading gives.
- §manager-winget: the broker passes every option it builds, and the value of each that takes one, before the custom parameters, `--custom`, `--override` and `--scope` included.
  The order binds the command line, not the decision.
  The `read-winget-scope-field-*` and `read-winget-scope-not-set-elevated-*` cases that have a `--` or a value-taking option show the scope that the decision reads, which no custom parameter changes by naming `--scope` after a `--` or as an option's value, whether the request has a `Scope` member or not, and not the command line.
- §install-location: the check never asks the operating system about a drive.
  `read-location-plain-other-drive` uses `Z:`, but a runner cannot show that no lookup happened.
- §managers, §manager-scoop, §manager-powershell: where a manager updates from the source recorded at install, the broker refuses an Update whose record names another source or cannot be read.
  That refusal comes after the decision and is not one, so the Update cases show only that the decision reads `Source.Name`.
- §manager-winget, §manager-powershell: the broker passes `--scope` and `user` or `machine` for a request with `Scope`, `--scope` and `machine` for an `Elevated` request without it when no custom parameter names `--scope`, and `-Scope AllUsers` or `-Scope CurrentUser` to a PowerShell7 Uninstall from `Scope`, or `-Scope AllUsers` to an `Elevated` PowerShell Install or Update or PowerShell7 Uninstall without it, and WinGet then runs no installer that the manifest declares for the user alone.
  The cases show the scope that the decision reads, not the command line or what the manager runs.
- §manager-winget: a `User` or `Machine` scope is the one the command asks WinGet for; the scope an installer acts in is not observable, so no case shows it.
- §manager-powershell: the broker runs an `Elevated` PowerShell Install or Update with a repository store that only administrators can change and whose only registration is `PSGallery`, and gives PowerShell7 no such store.
  No case can observe which store a command runs with: the cases show only that an `Elevated` PowerShell Install or Update is readable when `Source.Name` equals `PSGallery` ignoring ASCII case, and that an `Elevated` PowerShell7 Install or Update is unreadable.

- §manager-chocolatey: that Chocolatey runs another installer for an alternative source name, and in some versions reads a number as one of these names, and reads such a name with spaces around it, with a sign or in a list between commas, or matches its letters by more than ASCII case.
  The cases show the decision the contract fixes for such names, not what Chocolatey does with them.

## Gaps

None: the contract decides every clause of this part that a case could reach.

## Deliberately unchecked

- That an `OptIns` key makes the request use its opt-in whatever the manager and operation is checked by `evaluation/eval-carriage.json` (see `COVERAGE.evaluation.md`), so the cases here do not repeat it.
- Requests that are not well-formed, `Scope` `Machine` with `NonElevated` and `Scope` `User` with `Elevated` among them: a runner rejects them, so the reading never sees them.
- A `Scope` member of `User` with a `Machine` scope property, and a `Scope` member of `Machine` with a `User` scope property: no manager's reading gives them, since a field and a custom parameter that set the scope make it unknown, so no case reaches those alternatives of the two scope rules of §reading.
- U+0000, U+000A and U+000D in `Package.Id`, and the batch characters other than `%` in it: the wire character set of `Package.Id` excludes them, so no well-formed request has them.
- A Scoop local path as `Package.Id`: the wire character set of `Package.Id` excludes `\`, so only the source can be one.
- A `%`, `#` or host-part spelling in `Source.Name` alone: the rule names an Install's `Package.Id`, and a readable manifest Install has `Package.Id` equal to `Source.Name`, so a spelling in `Source.Name` alone already makes `Package.Id` differ from it.
- Bun under §missing-version: §manager-bun makes a request whose version is not a Semantic Versioning 2.0.0 version unreadable, so the check never sees a Bun version that is not concrete.
- The full `White_Space` and `Default_Ignorable_Code_Point` sets: the cases sample code points that tell the Unicode 16.0.0 properties from common platform whitespace tests.
- A `Source` selector against the unknown source of an Uninstall: §selection requires a selection naming a source to list operations without `Uninstall`, so no valid policy reaches that combination; `documents/selection.json` checks the rule (`doc-sel-named-source-*`).
- The alternative source rule of §manager-chocolatey on a `NonElevated` request: every `NonElevated` Chocolatey request is unreadable whatever its source, because its scope is `Machine` when `Scope` is absent, a `Scope` of `User` is unreadable and a `Scope` of `Machine` is not well-formed with `NonElevated`, so no readable control exists that differs in `Source.Name` only.
- An alternative source name with a space at either end, a sign, a comma or a character outside ASCII: such a `Source.Name` is unreadable under §reading or is not a plain source name, whatever it names.
  The `read-chocolatey-source-alternative-spelling-*` cases show that the request is unreadable under Chocolatey, not that the alternative source rule alone would make it so, since no case can isolate the rule from the other rules on these spellings.
- Each `Package.Id` character on its own: one case uses every allowed character, and several cases one character outside a reading's set.
