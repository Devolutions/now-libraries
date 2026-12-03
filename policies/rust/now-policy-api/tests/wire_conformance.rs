//! Runs the wire conformance fixtures of `policies/test-data/wire-conformance` against the 2.0 types.
//!
//! `WIRE_CONFORMANCE_DIR` replaces the fixture directory.

#![allow(unused_crate_dependencies, clippy::unwrap_used)]

use core::fmt::Write as _;
use std::path::PathBuf;

use now_policy_api::v2::{
    BypassRequest, BypassResponse, CancelResponse, CapabilitiesResponse, ClientRequirement, Endpoint, ErrorCode,
    ErrorResponse, EvaluationRequest, EvaluationResponse, ExecutionRequest, ExecutionResponse, HealthResponse,
    ManagementResponse, ReplacementRequest, ReplacementResponse, StatusResponse, ValidationRequest, ValidationResponse,
};
use serde::Serialize;
use serde::de::DeserializeOwned;
use serde_json::Value;

fn fixture_dir() -> PathBuf {
    match std::env::var_os("WIRE_CONFORMANCE_DIR") {
        Some(dir) => PathBuf::from(dir),
        None => PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../../test-data/wire-conformance"),
    }
}

fn read_json(path: &std::path::Path) -> Value {
    let text = std::fs::read_to_string(path).unwrap_or_else(|e| panic!("cannot read {}: {e}", path.display()));
    serde_json::from_str(&text).unwrap_or_else(|e| panic!("cannot parse {}: {e}", path.display()))
}

/// Compares JSON values as the format defines: object keys in any order, numbers by value.
fn json_eq(a: &Value, b: &Value) -> bool {
    match (a, b) {
        (Value::Object(a), Value::Object(b)) => {
            a.len() == b.len() && a.iter().all(|(k, v)| b.get(k).is_some_and(|w| json_eq(v, w)))
        }
        (Value::Array(a), Value::Array(b)) => a.len() == b.len() && a.iter().zip(b).all(|(v, w)| json_eq(v, w)),
        (Value::Number(a), Value::Number(b)) => match (a.as_i64(), b.as_i64(), a.as_u64(), b.as_u64()) {
            (Some(x), Some(y), _, _) => x == y,
            (_, _, Some(x), Some(y)) => x == y,
            _ => a.as_f64() == b.as_f64(),
        },
        _ => a == b,
    }
}

/// Deserializes `text` as `T`, and serializes the result when that succeeds.
///
/// The outer error is the deserialization error, which alone makes a case rejected; the inner one is a serialization failure.
fn round_trip<T: DeserializeOwned + Serialize>(text: &str) -> Result<Result<Value, String>, String> {
    let value: T = serde_json::from_str(text).map_err(|e| e.to_string())?;
    Ok(serde_json::to_value(&value).map_err(|e| format!("serialization failed: {e}")))
}

fn round_trip_as(type_name: &str, text: &str) -> Option<Result<Result<Value, String>, String>> {
    Some(match type_name {
        "HealthResponse" => round_trip::<HealthResponse>(text),
        "CapabilitiesResponse" => round_trip::<CapabilitiesResponse>(text),
        "EvaluationRequest" => round_trip::<EvaluationRequest>(text),
        "EvaluationResponse" => round_trip::<EvaluationResponse>(text),
        "ExecutionRequest" => round_trip::<ExecutionRequest>(text),
        "ExecutionResponse" => round_trip::<ExecutionResponse>(text),
        "BypassRequest" => round_trip::<BypassRequest>(text),
        "BypassResponse" => round_trip::<BypassResponse>(text),
        "StatusResponse" => round_trip::<StatusResponse>(text),
        "CancelResponse" => round_trip::<CancelResponse>(text),
        "ManagementResponse" => round_trip::<ManagementResponse>(text),
        "ValidationRequest" => round_trip::<ValidationRequest>(text),
        "ValidationResponse" => round_trip::<ValidationResponse>(text),
        "ReplacementRequest" => round_trip::<ReplacementRequest>(text),
        "ReplacementResponse" => round_trip::<ReplacementResponse>(text),
        "ErrorResponse" => round_trip::<ErrorResponse>(text),
        _ => return None,
    })
}

fn check_message_case(case: &Value) -> Result<(), String> {
    let type_name = case["type"].as_str().ok_or("missing type")?;

    let text = match (case.get("input"), case.get("inputText")) {
        (Some(input), None) => serde_json::to_string(input).map_err(|e| e.to_string())?,
        (None, Some(Value::String(text))) => text.clone(),
        _ => return Err("needs exactly one of input and inputText".to_owned()),
    };

    let outcome = round_trip_as(type_name, &text).ok_or_else(|| format!("unknown type {type_name}"))?;
    let expect = &case["expect"];

    if expect["rejected"] == Value::Bool(true) {
        return match outcome {
            Ok(_) => Err("accepted, expected rejection".to_owned()),
            Err(_) => Ok(()),
        };
    }

    if expect["accepted"] != Value::Bool(true) {
        return Err("expect is neither accepted nor rejected".to_owned());
    }

    let serialized = outcome.map_err(|e| format!("rejected, expected acceptance: {e}"))??;

    let expected = match expect.get("serializesAs") {
        Some(value) => value.clone(),
        None => match case.get("input") {
            Some(input) => input.clone(),
            None => serde_json::from_str(&text).map_err(|e| e.to_string())?,
        },
    };

    if json_eq(&serialized, &expected) {
        Ok(())
    } else {
        Err(format!("serialized as {serialized}, expected {expected}"))
    }
}

#[test]
fn messages() {
    let dir = fixture_dir().join("messages");
    let mut files: Vec<_> = std::fs::read_dir(&dir)
        .unwrap_or_else(|e| panic!("cannot read {}: {e}", dir.display()))
        .map(|entry| entry.expect("directory entry").path())
        .filter(|path| path.extension().is_some_and(|ext| ext == "json"))
        .collect();
    files.sort();
    assert!(!files.is_empty(), "no message files in {}", dir.display());

    let mut total = 0;
    let mut failures = String::new();
    let mut names = std::collections::HashSet::new();

    for file in files {
        let document = read_json(&file);
        let cases = document["cases"].as_array().expect("cases is a list");

        for case in cases {
            total += 1;
            let name = case["name"].as_str().unwrap_or("<unnamed>");

            if !names.insert(name.to_owned()) {
                let _ = writeln!(failures, "{name}: name is not unique");
            }

            if let Err(reason) = check_message_case(case) {
                let _ = writeln!(failures, "{name} ({}): {reason}", file.display());
            }
        }
    }

    assert!(failures.is_empty(), "failing cases out of {total}:\n{failures}");
}

#[test]
fn endpoints() {
    let document = read_json(&fixture_dir().join("endpoints.json"));
    let rows = document["endpoints"].as_array().expect("endpoints is a list");
    let mut failures = String::new();

    if rows.len() != Endpoint::ALL.len() {
        let _ = writeln!(
            failures,
            "fixture has {} rows, Endpoint::ALL has {}",
            rows.len(),
            Endpoint::ALL.len()
        );
    }

    for (row, endpoint) in rows.iter().zip(Endpoint::ALL) {
        let path = row["path"].as_str().unwrap_or("<no path>");
        let client = match endpoint.client() {
            ClientRequirement::Any => "any",
            ClientRequirement::Authenticated => "authenticated",
            ClientRequirement::ElevatedAdministrator => "administrator",
        };

        let mut problems = Vec::new();

        if row["method"] != endpoint.method().as_str() {
            problems.push(format!("method {}", endpoint.method().as_str()));
        }

        if row["path"] != endpoint.path() {
            problems.push(format!("path {}", endpoint.path()));
        }

        if row["bodyLimit"] != endpoint.body_limit() {
            problems.push(format!("body limit {}", endpoint.body_limit()));
        }

        if row["client"] != client {
            problems.push(format!("client {client}"));
        }

        // `Endpoint` does not name its body types, so `requestType` and `responseType` are the .NET runner's to check.

        if !problems.is_empty() {
            let _ = writeln!(failures, "{path}: differs in {}", problems.join(", "));
        }
    }

    assert!(failures.is_empty(), "failing endpoints:\n{failures}");
}

#[test]
fn error_codes() {
    let document = read_json(&fixture_dir().join("error-codes.json"));
    let rows = document["errorCodes"].as_array().expect("errorCodes is a list");
    let mut failures = String::new();

    for row in rows {
        let name = row["code"].as_str().unwrap_or("<no code>");

        match serde_json::from_value::<ErrorCode>(row["code"].clone()) {
            Ok(code) if row["status"] == code.http_status() => {}
            Ok(code) => {
                let _ = writeln!(
                    failures,
                    "{name}: status {}, fixture {}",
                    code.http_status(),
                    row["status"]
                );
            }
            Err(e) => {
                let _ = writeln!(failures, "{name}: {e}");
            }
        }
    }

    assert!(failures.is_empty(), "failing error codes:\n{failures}");
}
