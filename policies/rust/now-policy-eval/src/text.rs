//! Text comparison and patterns ([§text-comparison], [§patterns]).
//!
//! [§text-comparison]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#text-comparison
//! [§patterns]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#patterns

use crate::unicode_tables::{DEFAULT_IGNORABLE_CODE_POINT, SIMPLE_UPPERCASE, WHITE_SPACE};

/// Returns the simple uppercase mapping of `c` from `UnicodeData.txt` of Unicode 16.0.0, or `c` when it has none.
pub(crate) fn simple_uppercase(c: char) -> char {
    SIMPLE_UPPERCASE
        .binary_search_by_key(&u32::from(c), |(code_point, _)| *code_point)
        .ok()
        .and_then(|idx| char::from_u32(SIMPLE_UPPERCASE[idx].1))
        .unwrap_or(c)
}

/// Returns whether `a` and `b` are equal ignoring case ([§text-comparison]).
///
/// They are equal when they have the same code points after each code point is replaced by its simple uppercase mapping in `UnicodeData.txt` of Unicode 16.0.0, whatever the platform's casing.
///
/// [§text-comparison]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#text-comparison
pub fn eq_ignore_case(a: &str, b: &str) -> bool {
    a.chars().map(simple_uppercase).eq(b.chars().map(simple_uppercase))
}

/// Returns whether `c` has the `White_Space` property in `PropList.txt` of Unicode 16.0.0.
pub(crate) fn is_white_space(c: char) -> bool {
    in_ranges(WHITE_SPACE, c)
}

/// Returns whether `c` has the `Default_Ignorable_Code_Point` property in `DerivedCoreProperties.txt` of Unicode 16.0.0.
pub(crate) fn is_default_ignorable(c: char) -> bool {
    in_ranges(DEFAULT_IGNORABLE_CODE_POINT, c)
}

fn in_ranges(ranges: &[(u32, u32)], c: char) -> bool {
    let c = u32::from(c);
    ranges
        .binary_search_by(|(first, last)| {
            if c < *first {
                core::cmp::Ordering::Greater
            } else if *last < c {
                core::cmp::Ordering::Less
            } else {
                core::cmp::Ordering::Equal
            }
        })
        .is_ok()
}

/// Returns whether `pattern` matches the whole of `value` when characters compare ignoring case.
pub(crate) fn pattern_matches_ignore_case(pattern: &str, value: &str) -> bool {
    let pattern: Vec<char> = pattern.chars().map(simple_uppercase).collect();
    let value: Vec<char> = value.chars().map(simple_uppercase).collect();
    wildcard_matches(&pattern, &value)
}

/// Returns whether `pattern` matches the whole of `value` when characters compare exactly.
pub(crate) fn pattern_matches_exact(pattern: &str, value: &str) -> bool {
    let pattern: Vec<char> = pattern.chars().collect();
    let value: Vec<char> = value.chars().collect();
    wildcard_matches(&pattern, &value)
}

/// Applies `canonical` to the characters of `pattern` between `*`, keeping every `*`.
pub(crate) fn map_pattern_segments(pattern: &str, canonical: impl Fn(&str) -> String) -> String {
    pattern.split('*').map(canonical).collect::<Vec<_>>().join("*")
}

/// Matches `value` against `pattern`, where `*` matches any sequence of zero or more characters.
///
/// The text before the first `*` must start `value` and the text after the last `*` must end it.
/// Each text between two `*` is then found at its leftmost place after the previous one, which is enough because a later `*` can absorb whatever an earlier placement skipped.
// UNTESTED: the work is linear in the lengths of `pattern` and `value`.
// A policy can hold thousands of patterns, each matched against every value of a request, so a matcher that backtracks over long near-matches lets a policy within the size limit tie up the evaluator.
// Keep every search over `value` linear, as `find` is, when changing this function.
fn wildcard_matches(pattern: &[char], value: &[char]) -> bool {
    let mut segments = pattern.split(|c| *c == '*');
    let first = segments.next().unwrap_or_default();
    let Some(last) = segments.next_back() else {
        return pattern == value;
    };

    let Some(middle) = value.strip_prefix(first).and_then(|rest| rest.strip_suffix(last)) else {
        return false;
    };

    let mut rest = middle;
    for segment in segments {
        match find(rest, segment) {
            Some(end) => rest = &rest[end..],
            None => return false,
        }
    }
    true
}

/// Returns the end of the leftmost occurrence of `needle` in `haystack`, searching in linear time (Knuth-Morris-Pratt).
fn find(haystack: &[char], needle: &[char]) -> Option<usize> {
    if needle.is_empty() {
        return Some(0);
    }

    // `border[i]` is the length of the longest proper prefix of `needle[..=i]` that is also its suffix.
    let mut border = vec![0; needle.len()];
    let mut len = 0;
    for i in 1..needle.len() {
        while len > 0 && needle[i] != needle[len] {
            len = border[len - 1];
        }
        if needle[i] == needle[len] {
            len += 1;
        }
        border[i] = len;
    }

    let mut matched = 0;
    for (i, c) in haystack.iter().enumerate() {
        while matched > 0 && *c != needle[matched] {
            matched = border[matched - 1];
        }
        if *c == needle[matched] {
            matched += 1;
            if matched == needle.len() {
                return Some(i + 1);
            }
        }
    }
    None
}
