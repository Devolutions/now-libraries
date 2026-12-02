//! Comparing text ignoring case.

use now_policy_eval::eq_ignore_case;
use rstest::rstest;

#[rstest]
// oracle: contract policies/CONTRACT.policy.md §text-comparison
// oracle: spec Unicode 16.0.0 UnicodeData.txt
#[case::ascii("winget", "WINGET", true)]
#[case::prefix("winget", "WINGET2", false)]
// U+1F80 maps to U+1F88, although its full uppercase mapping is two code points.
#[case::simple_mapping("\u{1F80}", "\u{1F88}", true)]
// U+00DF has no simple uppercase mapping, so it equals neither its full mapping `SS` nor U+1E9E.
#[case::sharp_s_and_ss("\u{DF}", "SS", false)]
#[case::sharp_s_and_capital_sharp_s("\u{DF}", "\u{1E9E}", false)]
// U+212A KELVIN SIGN has no uppercase mapping, and `k` maps to U+004B.
#[case::kelvin_sign("k", "\u{212A}", false)]
// U+0130 has no uppercase mapping, and `i` maps to U+0049.
#[case::capital_i_with_dot("i", "\u{130}", false)]
// No normalization applies, so a precomposed letter differs from its decomposition.
#[case::decomposed("\u{E9}", "e\u{301}", false)]
fn text_compares_ignoring_case_by_simple_uppercase(#[case] a: &str, #[case] b: &str, #[case] equal: bool) {
    assert_eq!(eq_ignore_case(a, b), equal);
    // oracle: property commutative
    assert_eq!(eq_ignore_case(b, a), equal);
}
