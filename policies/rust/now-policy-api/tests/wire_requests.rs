//! Package request equality and the projection of an execution request, which replay and `RequestIdConflict` rely on.

#![allow(unused_crate_dependencies, clippy::unwrap_used)]

use now_policy_api::v2::{ExecutionRequest, PackageRequest};
use serde_json::{Value, json};

/// A change to one place of a request.
type Edit = fn(&mut Value);

fn full_request() -> Value {
    json!({
        "Operation": "Install",
        "Manager": "Winget",
        "Source": {"Name": "winget"},
        "Package": {"Id": "Contoso.Tool", "Version": "1.2.3", "Architecture": "X64"},
        "Scope": "Machine",
        "Elevation": "Elevated",
        "OptIns": {"CustomParameters": {"Values": ["--locale", "en-US"]}, "NoUpgrade": {}}
    })
}

fn package_request(value: &Value) -> PackageRequest {
    serde_json::from_value(value.clone()).unwrap()
}

fn execution_request(value: &Value, request_id: &str) -> ExecutionRequest {
    let mut value = value.clone();
    value["RequestId"] = json!(request_id);
    serde_json::from_value(value).unwrap()
}

// oracle: contract policies/CONTRACT.wire.md §equal-requests (`RequestId` ignored, every other member compared).
// Catches a projection that drops or changes a member, which would let a different request replay an operation.
#[test]
fn projection_keeps_every_member_but_the_request_id() {
    let request = execution_request(&full_request(), "req-1");

    assert_eq!(serde_json::to_value(request.package_request()).unwrap(), full_request());
    assert_eq!(
        execution_request(&full_request(), "req-1").package_request(),
        execution_request(&full_request(), "req-2").package_request()
    );
}

// oracle: contract policies/CONTRACT.wire.md §equal-requests (objects compare whatever the order of their keys).
#[test]
fn key_order_does_not_matter() {
    let reordered = r#"{"OptIns": {"NoUpgrade": {}, "CustomParameters": {"Values": ["--locale", "en-US"]}}, "Elevation": "Elevated", "Scope": "Machine", "Package": {"Architecture": "X64", "Version": "1.2.3", "Id": "Contoso.Tool"}, "Source": {"Name": "winget"}, "Manager": "Winget", "Operation": "Install"}"#;

    assert_eq!(
        serde_json::from_str::<PackageRequest>(reordered).unwrap(),
        package_request(&full_request())
    );
}

// oracle: contract policies/CONTRACT.wire.md §equal-requests (the same members, lists with equal entries in the same order).
// Each case changes one thing in the full request, so equality must tell it apart.
#[test]
fn requests_that_differ_in_one_place_are_not_equal() {
    let edits: [(&str, Edit); 6] = [
        ("absent Scope", |v| {
            v.as_object_mut().unwrap().remove("Scope");
        }),
        ("absent OptIns", |v| {
            v.as_object_mut().unwrap().remove("OptIns");
        }),
        ("absent Package.Version", |v| {
            v["Package"].as_object_mut().unwrap().remove("Version");
        }),
        ("list order", |v| {
            v["OptIns"]["CustomParameters"]["Values"] = json!(["en-US", "--locale"]);
        }),
        ("extra opt-in", |v| {
            v["OptIns"]["Interactive"] = json!({});
        }),
        ("other case in a string", |v| {
            v["Package"]["Id"] = json!("contoso.tool");
        }),
    ];

    let original = package_request(&full_request());

    for (name, edit) in edits {
        let mut edited = full_request();
        edit(&mut edited);

        assert_ne!(package_request(&edited), original, "{name}");
        assert_ne!(
            execution_request(&edited, "req-1").package_request(),
            execution_request(&full_request(), "req-1").package_request(),
            "{name}"
        );
    }
}
