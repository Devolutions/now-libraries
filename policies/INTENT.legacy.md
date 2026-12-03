Support for earlier formats is best effort: the current policy format, the current request encoding and their code paths stay clean, and nothing in them exists only to keep an earlier format working.
Each earlier format is read in its own code path, apart from the current reader and evaluator, so that removing it deletes that code without changing them.

<a id="format-1"></a>
## Policies in format 1.x

The broker converts a 1.x policy in memory when it loads it.
Where a 1.x construct has no exact 2.x equivalent, the conversion uses the closest 2.x form that never allows a request the 1.x policy denied, judged with the current request reading and comparisons rather than those of the 1.x broker, and reports each difference.
It refuses a policy only when no such form exists, and reports the refusal.
Refusing is acceptable even though, after an upgrade, a refused policy leaves the broker refusing every request on that machine until the policy is replaced.
Judged this way, a source name and a pre-release setting still convert to a form that allows requests the 1.x broker refused, because 1.x judged them from what the client claimed rather than from what the broker runs: a source name governs only installs and updates, since no manager limits an uninstall to a source, and a pre-release setting becomes a test of the version actually installed.
A 1.x priority ordering converts exactly when the conversion can establish that Deny always winning, with grants adding up, gives every request the same outcome; otherwise the conversion keeps every Deny, so the converted policy may deny more than the original but never allows more.
Editors convert a 1.x file and save it as 2.x.
Reading 1.x policies is deprecated and is removed in a future release; users migrate their policies before then.
The intention is not to author policies for Devolutions Agents that cannot receive pushed policies, because the 2.x format precedes any central authority pushing policies.

<a id="wire-1"></a>
## Earlier request encoding

The broker serves the earlier encoding on its earlier paths and answers with the earlier response, in its own code path, until a future release drops it.
That handling is best effort: it may refuse a request whose conversion is hard, and the code path documents each such choice.
