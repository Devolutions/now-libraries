//! The version scheme ([§version-scheme]).
//!
//! [§version-scheme]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#version-scheme

use core::cmp::Ordering;

use crate::values::Manager;

/// A version of the contract's version scheme ([§version-scheme]).
///
/// Versions compare as the scheme orders them, so `1.2` equals `1.2.0` and build metadata never affects a comparison.
///
/// [§version-scheme]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#version-scheme
#[derive(Debug, Clone)]
pub struct Version {
    /// Release components without leading zeros, with trailing zero components removed.
    release: Vec<String>,
    /// The number of release components as written.
    release_count: usize,
    /// Pre-release identifiers; empty when the version has no pre-release.
    prerelease: Vec<String>,
}

impl Version {
    /// Reads `text` as a version, or returns `None` when it is not one.
    pub fn parse(text: &str) -> Option<Self> {
        let text = text.strip_prefix(['v', 'V']).unwrap_or(text);

        let (text, build) = match text.split_once('+') {
            Some((text, build)) => (text, Some(build)),
            None => (text, None),
        };
        if let Some(build) = build
            && !build
                .bytes()
                .all(|b| b.is_ascii_alphanumeric() || b == b'-' || b == b'.')
        {
            return None;
        }

        let (release_text, prerelease_text) = match text.split_once('-') {
            Some((release, prerelease)) => (release, Some(prerelease)),
            None => (text, None),
        };

        let mut release = Vec::new();
        for component in release_text.split('.') {
            if component.is_empty() || !component.bytes().all(|b| b.is_ascii_digit()) {
                return None;
            }
            release.push(component.trim_start_matches('0').to_owned());
        }
        let release_count = release.len();
        while release.last().is_some_and(String::is_empty) {
            release.pop();
        }

        let mut prerelease = Vec::new();
        if let Some(prerelease_text) = prerelease_text {
            for identifier in prerelease_text.split('.') {
                let valid = !identifier.is_empty()
                    && identifier.bytes().all(|b| b.is_ascii_alphanumeric() || b == b'-')
                    && !(is_numeric(identifier) && 1 < identifier.len() && identifier.starts_with('0'));
                if !valid {
                    return None;
                }
                prerelease.push(identifier.to_owned());
            }
        }

        Some(Self {
            release,
            release_count,
            prerelease,
        })
    }

    /// Returns the number of release components as written.
    pub(crate) fn release_count(&self) -> usize {
        self.release_count
    }

    /// Returns whether the version is a pre-release under `manager` ([§def-pre-release]).
    ///
    /// A version is a pre-release when it has a pre-release, except under `Winget`, where no version is a pre-release.
    ///
    /// [§def-pre-release]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#def-pre-release
    pub fn is_prerelease(&self, manager: Manager) -> bool {
        self.has_prerelease() && manager != Manager::Winget
    }

    fn has_prerelease(&self) -> bool {
        !self.prerelease.is_empty()
    }
}

/// Returns whether `text` is a version as [Semantic Versioning 2.0.0] defines it.
///
/// [Semantic Versioning 2.0.0]: https://semver.org/spec/v2.0.0.html
pub(crate) fn is_semantic_version(text: &str) -> bool {
    let (text, build) = match text.split_once('+') {
        Some((text, build)) => (text, Some(build)),
        None => (text, None),
    };
    let (core, prerelease) = match text.split_once('-') {
        Some((core, prerelease)) => (core, Some(prerelease)),
        None => (text, None),
    };

    let is_identifier =
        |identifier: &str| !identifier.is_empty() && identifier.bytes().all(|b| b.is_ascii_alphanumeric() || b == b'-');
    let has_leading_zero = |identifier: &str| 1 < identifier.len() && identifier.starts_with('0');

    let core: Vec<&str> = core.split('.').collect();
    core.len() == 3
        && core
            .iter()
            .all(|component| is_numeric(component) && !component.is_empty() && !has_leading_zero(component))
        && prerelease.is_none_or(|prerelease| {
            prerelease.split('.').all(|identifier| {
                is_identifier(identifier) && !(is_numeric(identifier) && has_leading_zero(identifier))
            })
        })
        && build.is_none_or(|build| build.split('.').all(is_identifier))
}

impl PartialEq for Version {
    fn eq(&self, other: &Self) -> bool {
        self.cmp(other) == Ordering::Equal
    }
}

impl Eq for Version {}

impl PartialOrd for Version {
    fn partial_cmp(&self, other: &Self) -> Option<Ordering> {
        Some(self.cmp(other))
    }
}

impl Ord for Version {
    fn cmp(&self, other: &Self) -> Ordering {
        // Trailing zero components are removed, so comparing the remaining components with missing ones as zero is a plain sequence comparison.
        let release = self
            .release
            .iter()
            .map(|component| (component.len(), component))
            .cmp(other.release.iter().map(|component| (component.len(), component)));

        release.then_with(|| match (self.has_prerelease(), other.has_prerelease()) {
            (false, false) => Ordering::Equal,
            (false, true) => Ordering::Greater,
            (true, false) => Ordering::Less,
            (true, true) => compare_prerelease(&self.prerelease, &other.prerelease),
        })
    }
}

fn is_numeric(identifier: &str) -> bool {
    identifier.bytes().all(|b| b.is_ascii_digit())
}

/// Compares pre-releases by Semantic Versioning 2.0.0 precedence.
fn compare_prerelease(a: &[String], b: &[String]) -> Ordering {
    for (a, b) in a.iter().zip(b) {
        let ordering = match (is_numeric(a), is_numeric(b)) {
            (true, true) => a.len().cmp(&b.len()).then_with(|| a.cmp(b)),
            (true, false) => Ordering::Less,
            (false, true) => Ordering::Greater,
            (false, false) => a.as_bytes().cmp(b.as_bytes()),
        };
        if ordering != Ordering::Equal {
            return ordering;
        }
    }
    a.len().cmp(&b.len())
}
