//! Reading versions of the version scheme.

use now_policy_eval::{Manager, Version};
use rstest::rstest;

#[rstest]
// oracle: contract policies/CONTRACT.policy.md §version-scheme
#[case::prerelease("1.2.3-beta.1", Manager::PowerShell, true)]
#[case::prerelease_after_v("v2.0.0-rc.1", Manager::Npm, true)]
#[case::release("1.2.3", Manager::PowerShell, false)]
#[case::build_metadata("1.2.3+build-5", Manager::PowerShell7, false)]
// Under `Winget`, no version is a pre-release.
#[case::winget_prerelease("1.2.3-beta.1", Manager::Winget, false)]
fn version_is_a_prerelease_when_it_has_one_outside_winget(
    #[case] text: &str,
    #[case] manager: Manager,
    #[case] prerelease: bool,
) {
    let version = Version::parse(text).expect("test version");
    assert_eq!(version.is_prerelease(manager), prerelease);
}
