//! Implementation-agnostic package broker server facade, HTTP router, and OpenAPI generator.

use std::sync::Arc;

use aide::axum::ApiRouter;
use aide::axum::routing::{get_with, post_with, put_with};
use aide::openapi::OpenApi;
use aide::transform::TransformOperation;
use async_trait::async_trait;
use axum::Json;
use axum::extract::State;
use axum::extract::rejection::JsonRejection;
use axum::http::{HeaderMap, StatusCode, header};
use axum::response::{IntoResponse, Response};
use serde::Serialize;

use now_policy_api::{
    API_VERSION_STR, CancelRequest, CancelResponse, CapabilitiesResponse, ErrorCode, ErrorResponse, EvaluationResponse,
    ExecutionResponse, GrantExecutionResponse, HealthResponse, PACKAGE_GRANT_HEADER, PackageGrant, PackageRequest,
    PolicyManagementResponse, PolicyReplacementRequest, PolicyReplacementResponse, PolicyResponse,
    PolicyValidationRequest, PolicyValidationResponse, ServerContext, StatusRequest, StatusResponse,
};
use schemars::SchemaGenerator;

pub const MAX_REQUEST_BODY_BYTES: usize = 256 * 1024;
pub const MAX_POLICY_MANAGEMENT_BODY_BYTES: usize = 16 * 1024 * 1024;

const GRANT_EXECUTION_PATH: &str = "/v1/package-operations/execute-grant";
const MAX_ERROR_MESSAGE_CHARS: usize = 2048;
const MAX_ERROR_DETAIL_CODE_CHARS: usize = 128;
const MAX_ERROR_DETAIL_PATH_CHARS: usize = 512;

/// Implementation-neutral contract exposed by a package broker server.
#[async_trait]
pub trait PackageBrokerServer: Send + Sync {
    async fn health(&self) -> HealthResponse;
    async fn capabilities(&self) -> CapabilitiesResponse;
    async fn active_policy(&self) -> Result<PolicyResponse, ErrorResponse>;
    async fn policy_management(&self) -> Result<PolicyManagementResponse, ErrorResponse>;
    async fn validate_policy(
        &self,
        request: PolicyValidationRequest,
    ) -> Result<PolicyValidationResponse, ErrorResponse>;
    async fn replace_policy(
        &self,
        request: PolicyReplacementRequest,
    ) -> Result<PolicyReplacementResponse, ErrorResponse>;
    async fn evaluate(&self, request: PackageRequest) -> Result<EvaluationResponse, ErrorResponse>;
    async fn execute(&self, request: PackageRequest) -> Result<ExecutionResponse, ErrorResponse>;

    /// Executes a request authorized by a remote grant.
    ///
    /// The router has already validated the grant syntax and the request envelope.
    /// Implementations must authenticate the pipe client and validate the grant and all execution-affecting fields
    /// before consuming the grant or submitting work.
    /// Implementations must not log the grant or place it in any error message.
    /// Responses and errors must not include captured output, command previews or execution command lines.
    /// Implementations must return a contract rejection code only when that request started no work.
    /// The default reports that the broker does not support grants.
    async fn execute_grant(
        &self,
        request: PackageRequest,
        grant: PackageGrant,
    ) -> Result<GrantExecutionResponse, ErrorResponse> {
        let _ = (request, grant);
        Err(error_response(
            self.capabilities().await.server,
            ErrorCode::UnsupportedEndpoint,
            "grant execution is not supported by this broker",
        ))
    }

    async fn status(&self, request: StatusRequest) -> Result<StatusResponse, ErrorResponse>;
    async fn cancel(&self, request: CancelRequest) -> Result<CancelResponse, ErrorResponse>;
}

/// Shared package broker server object used by the reusable HTTP router.
pub type SharedPackageBrokerServer = Arc<dyn PackageBrokerServer>;

/// Build the broker API router backed by a concrete [`PackageBrokerServer`].
///
/// Runtime implementations only need to implement [`PackageBrokerServer`]; this crate owns the
/// route binding and uses the same route definitions for OpenAPI generation.
pub fn api_router(server: impl PackageBrokerServer + 'static) -> ApiRouter<()> {
    api_routes().with_state::<()>(Arc::new(server))
}

/// Build the broker API router from an already shared server object.
pub fn api_router_from_shared(server: SharedPackageBrokerServer) -> ApiRouter<()> {
    api_routes().with_state::<()>(server)
}

fn api_routes() -> ApiRouter<SharedPackageBrokerServer> {
    ApiRouter::new()
        .api_route("/v1/health", get_with(health_handler, health_docs))
        .api_route("/v1/capabilities", get_with(capabilities_handler, capabilities_docs))
        .api_route("/v1/policy", get_with(policy_handler, policy_docs))
        .api_route(
            "/v1/policy/management",
            get_with(policy_management_handler, policy_management_docs),
        )
        .api_route(
            "/v1/policy/validate",
            post_with(policy_validation_handler, policy_validation_docs)
                .layer(axum::extract::DefaultBodyLimit::max(MAX_POLICY_MANAGEMENT_BODY_BYTES)),
        )
        .api_route(
            "/v1/policy",
            put_with(policy_replacement_handler, policy_replacement_docs)
                .layer(axum::extract::DefaultBodyLimit::max(MAX_POLICY_MANAGEMENT_BODY_BYTES)),
        )
        .api_route(
            "/v1/package-operations/evaluate",
            post_with(evaluate_handler, evaluate_docs)
                .layer(axum::extract::DefaultBodyLimit::max(MAX_REQUEST_BODY_BYTES)),
        )
        .api_route(
            "/v1/package-operations/execute",
            post_with(execute_handler, execute_docs)
                .layer(axum::extract::DefaultBodyLimit::max(MAX_REQUEST_BODY_BYTES)),
        )
        .api_route(
            GRANT_EXECUTION_PATH,
            post_with(execute_grant_handler, execute_grant_docs)
                .layer(axum::extract::DefaultBodyLimit::max(MAX_REQUEST_BODY_BYTES)),
        )
        .api_route(
            "/v1/package-operations/get-status",
            post_with(status_handler, status_docs).layer(axum::extract::DefaultBodyLimit::max(MAX_REQUEST_BODY_BYTES)),
        )
        .api_route(
            "/v1/package-operations/cancel",
            post_with(cancel_handler, cancel_docs).layer(axum::extract::DefaultBodyLimit::max(MAX_REQUEST_BODY_BYTES)),
        )
}

/// Build the OpenAPI 3 document for the package broker API from the Rust types.
pub fn openapi() -> OpenApi {
    use aide::openapi::Info;

    let mut api = OpenApi {
        info: Info {
            title: "Devolutions NOW Package Broker API".to_owned(),
            version: API_VERSION_STR.to_owned(),
            description: Some(
                "HTTP API exposed by a Devolutions NOW package broker facade over a Windows named pipe.".to_owned(),
            ),
            ..Info::default()
        },
        ..OpenApi::default()
    };

    aide::generate::in_context(|ctx| {
        ctx.schema = openapi_schema_generator();
    });

    let _ = api_routes().finish_api(&mut api);
    register_policy_management_body_limits(&mut api);
    register_grant_header(&mut api);
    register_policy_schema(&mut api);
    normalize_openapi_31_nullable(&mut api);
    api
}

fn openapi_schema_generator() -> SchemaGenerator {
    use schemars::generate::SchemaSettings;

    SchemaSettings::openapi3().into()
}

fn register_policy_management_body_limits(api: &mut OpenApi) {
    const EXTENSION: &str = "x-max-request-body-bytes";

    let paths = api.paths.as_mut().expect("BUG: API routes should generate paths");
    for (path, method) in [("/v1/policy/validate", "post"), ("/v1/policy", "put")] {
        let path_item = paths
            .paths
            .get_mut(path)
            .and_then(aide::openapi::ReferenceOr::as_item_mut)
            .unwrap_or_else(|| panic!("BUG: missing generated OpenAPI path {path}"));
        let operation = match method {
            "post" => path_item.post.as_mut(),
            "put" => path_item.put.as_mut(),
            _ => unreachable!("BUG: unsupported policy management method"),
        }
        .unwrap_or_else(|| panic!("BUG: missing generated OpenAPI operation {method} {path}"));
        operation.extensions.insert(
            EXTENSION.to_owned(),
            serde_json::json!(MAX_POLICY_MANAGEMENT_BODY_BYTES),
        );
    }
}

fn register_grant_header(api: &mut OpenApi) {
    use aide::openapi::{HeaderStyle, Parameter, ParameterData, ParameterSchemaOrContent, ReferenceOr, SchemaObject};

    let operation = api
        .paths
        .as_mut()
        .expect("BUG: API routes should generate paths")
        .paths
        .get_mut(GRANT_EXECUTION_PATH)
        .and_then(ReferenceOr::as_item_mut)
        .and_then(|path_item| path_item.post.as_mut())
        .expect("BUG: missing generated OpenAPI operation for grant execution");

    operation.parameters.push(ReferenceOr::Item(Parameter::Header {
        parameter_data: ParameterData {
            name: PACKAGE_GRANT_HEADER.to_owned(),
            description: Some(
                "Remote execution grant, 1 to 2,048 ASCII characters. The header must appear exactly once.".to_owned(),
            ),
            required: true,
            deprecated: None,
            format: ParameterSchemaOrContent::Schema(SchemaObject {
                json_schema: schemars::json_schema!({
                    "type": "string",
                    "minLength": 1,
                    "maxLength": 2048,
                    "pattern": "^[A-Za-z0-9][A-Za-z0-9._~:-]*$"
                }),
                external_docs: None,
                example: None,
            }),
            example: None,
            examples: Default::default(),
            explode: None,
            extensions: Default::default(),
        },
        style: HeaderStyle::Simple,
    }));
}

fn register_policy_schema(api: &mut OpenApi) {
    use std::collections::BTreeMap;

    use aide::openapi::{Components, SchemaObject};
    use now_policy::{PolicyDocument, PolicyDraftDocument};

    let mut generator = openapi_schema_generator();
    let _ = generator.subschema_for::<PolicyDocument>();
    let _ = generator.subschema_for::<PolicyDraftDocument>();
    let definitions = generator.take_definitions(true);
    let renames: BTreeMap<_, _> = definitions
        .keys()
        .map(|name| {
            let component_name = if matches!(name.as_str(), "PolicyDocument" | "PolicyDraftDocument") {
                name.clone()
            } else {
                format!("PolicyModel{name}")
            };
            (name.clone(), component_name)
        })
        .collect();

    let components = api.components.get_or_insert_with(Components::default);

    for (name, schema) in definitions {
        let component_name = renames
            .get(&name)
            .expect("BUG: every policy schema definition should have a namespaced component");
        components
            .schemas
            .entry(component_name.clone())
            .or_insert_with(|| SchemaObject {
                json_schema: rewrite_policy_schema_refs(schema, &renames),
                external_docs: None,
                example: None,
            });
    }
}

fn rewrite_policy_schema_refs(
    schema: serde_json::Value,
    renames: &std::collections::BTreeMap<String, String>,
) -> schemars::Schema {
    fn rewrite(value: &mut serde_json::Value, renames: &std::collections::BTreeMap<String, String>) {
        match value {
            serde_json::Value::String(reference) => {
                for prefix in ["#/components/schemas/", "#/$defs/", "#/definitions/"] {
                    if let Some(name) = reference.strip_prefix(prefix)
                        && let Some(replacement) = renames.get(name)
                    {
                        *reference = format!("#/components/schemas/{replacement}");
                        break;
                    }
                }
            }
            serde_json::Value::Array(values) => {
                for value in values {
                    rewrite(value, renames);
                }
            }
            serde_json::Value::Object(values) => {
                for value in values.values_mut() {
                    rewrite(value, renames);
                }
            }
            _ => {}
        }
    }

    let mut value = schema;
    rewrite(&mut value, renames);
    schemars::Schema::try_from(value).expect("BUG: rewritten policy schema should remain valid")
}

fn normalize_openapi_31_nullable(api: &mut OpenApi) {
    fn normalize(value: &mut serde_json::Value) {
        match value {
            serde_json::Value::Array(values) => {
                for value in values {
                    normalize(value);
                }
            }
            serde_json::Value::Object(values) => {
                for value in values.values_mut() {
                    normalize(value);
                }

                if values.remove("nullable") != Some(serde_json::Value::Bool(true)) {
                    return;
                }

                match values.remove("type") {
                    Some(serde_json::Value::String(schema_type)) => {
                        values.insert("type".to_owned(), serde_json::json!([schema_type, "null"]));
                    }
                    Some(serde_json::Value::Array(mut schema_types)) => {
                        if !schema_types.iter().any(|schema_type| schema_type == "null") {
                            schema_types.push(serde_json::Value::String("null".to_owned()));
                        }
                        values.insert("type".to_owned(), serde_json::Value::Array(schema_types));
                    }
                    Some(schema_type) => {
                        values.insert("type".to_owned(), schema_type);
                    }
                    _ if values
                        .get("enum")
                        .and_then(serde_json::Value::as_array)
                        .is_some_and(|variants| variants.iter().any(serde_json::Value::is_null)) => {}
                    _ => {
                        let non_null_schema = serde_json::Value::Object(std::mem::take(values));
                        values.insert(
                            "anyOf".to_owned(),
                            serde_json::json!([non_null_schema, { "type": "null" }]),
                        );
                    }
                }
            }
            _ => {}
        }
    }

    let Some(components) = api.components.as_mut() else {
        return;
    };
    for schema in components.schemas.values_mut() {
        let mut value =
            serde_json::to_value(&schema.json_schema).expect("BUG: generated OpenAPI schema should serialize");
        normalize(&mut value);
        schema.json_schema =
            schemars::Schema::try_from(value).expect("BUG: normalized OpenAPI schema should remain valid");
    }
}

async fn health_handler(State(server): State<SharedPackageBrokerServer>) -> Json<HealthResponse> {
    Json(server.health().await)
}

async fn capabilities_handler(State(server): State<SharedPackageBrokerServer>) -> Json<CapabilitiesResponse> {
    Json(server.capabilities().await)
}

async fn policy_handler(State(server): State<SharedPackageBrokerServer>) -> Response {
    broker_result(server.active_policy().await)
}

async fn policy_management_handler(State(server): State<SharedPackageBrokerServer>) -> Response {
    broker_result(server.policy_management().await)
}

async fn policy_validation_handler(
    State(server): State<SharedPackageBrokerServer>,
    request: Result<Json<PolicyValidationRequest>, JsonRejection>,
) -> Response {
    match request {
        Ok(Json(request)) => broker_result(server.validate_policy(request).await),
        Err(rejection) => request_rejection(&server, rejection, ErrorCode::MalformedDraft).await,
    }
}

async fn policy_replacement_handler(
    State(server): State<SharedPackageBrokerServer>,
    request: Result<Json<PolicyReplacementRequest>, JsonRejection>,
) -> Response {
    match request {
        Ok(Json(request)) => broker_result(server.replace_policy(request).await),
        Err(rejection) => request_rejection(&server, rejection, ErrorCode::MalformedDraft).await,
    }
}

async fn evaluate_handler(
    State(server): State<SharedPackageBrokerServer>,
    request: Result<Json<PackageRequest>, JsonRejection>,
) -> Response {
    match request {
        Ok(Json(request)) => broker_result(server.evaluate(request).await),
        Err(rejection) => request_rejection(&server, rejection, ErrorCode::BadRequest).await,
    }
}

async fn execute_handler(
    State(server): State<SharedPackageBrokerServer>,
    headers: HeaderMap,
    request: Result<Json<PackageRequest>, JsonRejection>,
) -> Response {
    if headers.contains_key(PACKAGE_GRANT_HEADER) {
        return rejection_response(
            &server,
            ErrorCode::BadRequest,
            "the grant header is not accepted on this endpoint",
        )
        .await;
    }

    match request {
        Ok(Json(request)) => broker_result(server.execute(request).await),
        Err(rejection) => request_rejection(&server, rejection, ErrorCode::BadRequest).await,
    }
}

async fn execute_grant_handler(
    State(server): State<SharedPackageBrokerServer>,
    headers: HeaderMap,
    request: Result<Json<PackageRequest>, JsonRejection>,
) -> Response {
    let grant = match grant_from_headers(&headers) {
        Ok(grant) => grant,
        Err((code, message)) => return rejection_response(&server, code, message).await,
    };

    if !accepts_json(&headers) {
        return rejection_response(
            &server,
            ErrorCode::BadRequest,
            "Accept must be a single application/json header",
        )
        .await;
    }

    if !has_json_content_type(&headers) {
        return rejection_response(
            &server,
            ErrorCode::UnsupportedMediaType,
            "request Content-Type must be application/json",
        )
        .await;
    }

    let request = match request {
        Ok(Json(request)) => request,
        Err(rejection) => return request_rejection(&server, rejection, ErrorCode::BadRequest).await,
    };

    if request.request_version.0 != API_VERSION_STR {
        return rejection_response(&server, ErrorCode::BadRequest, "unsupported request version").await;
    }

    if (request.source.name.is_empty()
        && (request.operation == now_policy_api::Operation::Install || request.source.url.is_some()))
        || (request.operation == now_policy_api::Operation::Uninstall
            && (!request.source.name.is_empty() || request.source.url.is_some()))
    {
        return rejection_response(
            &server,
            ErrorCode::ValidationFailed,
            "invalid execution feed for the requested operation",
        )
        .await;
    }

    let request_id = request.request_id.clone();
    match server.execute_grant(request, grant).await {
        Ok(response) if response.request_id == request_id && response.validate().is_ok() => {
            (StatusCode::OK, Json(response)).into_response()
        }
        Ok(_) => internal_error_response(&server).await,
        Err(error) if is_valid_grant_error(&error) => (error_status(error.code), Json(error)).into_response(),
        Err(_) => internal_error_response(&server).await,
    }
}

fn grant_from_headers(headers: &HeaderMap) -> Result<PackageGrant, (ErrorCode, &'static str)> {
    let mut values = headers.get_all(PACKAGE_GRANT_HEADER).iter();
    let Some(value) = values.next() else {
        return Err((ErrorCode::Unauthenticated, "the grant header is required"));
    };
    if values.next().is_some() {
        return Err((ErrorCode::BadRequest, "the grant header must appear exactly once"));
    }

    value
        .to_str()
        .ok()
        .and_then(|value| PackageGrant::parse(value).ok())
        .ok_or((ErrorCode::BadRequest, "the grant header is malformed"))
}

fn accepts_json(headers: &HeaderMap) -> bool {
    let mut values = headers.get_all(header::ACCEPT).iter();
    match (values.next(), values.next()) {
        (Some(value), None) => value
            .to_str()
            .is_ok_and(|value| value.trim().eq_ignore_ascii_case("application/json")),
        _ => false,
    }
}

fn has_json_content_type(headers: &HeaderMap) -> bool {
    let mut values = headers.get_all(header::CONTENT_TYPE).iter();
    match (values.next(), values.next()) {
        (Some(value), None) => value.to_str().is_ok_and(|value| {
            value
                .split(';')
                .next()
                .is_some_and(|media_type| media_type.trim().eq_ignore_ascii_case("application/json"))
        }),
        _ => false,
    }
}

/// Checks the `ErrorResponse` constraints of the grant route, which has no `Validation` or `Management` members.
///
/// Only grant-route error codes pass through; `NotFound` in particular would turn into the 404 that clients read as
/// a Broker without the route.
fn is_valid_grant_error(error: &ErrorResponse) -> bool {
    let chars_within = |value: &str, max: usize| value.chars().take(max + 1).count() <= max;

    matches!(
        error.code,
        ErrorCode::BadRequest
            | ErrorCode::Unauthenticated
            | ErrorCode::Unauthorized
            | ErrorCode::Forbidden
            | ErrorCode::Conflict
            | ErrorCode::PayloadTooLarge
            | ErrorCode::UnsupportedMediaType
            | ErrorCode::ValidationFailed
            | ErrorCode::UnsupportedEndpoint
            | ErrorCode::BrokerPaused
            | ErrorCode::BrokerBusy
            | ErrorCode::InternalError
            | ErrorCode::Timeout
    ) && error.validation.is_none()
        && error.management.is_none()
        && !error.message.is_empty()
        && chars_within(&error.message, MAX_ERROR_MESSAGE_CHARS)
        && error.details.iter().all(|detail| {
            !detail.message.is_empty()
                && chars_within(&detail.message, MAX_ERROR_MESSAGE_CHARS)
                && detail
                    .code
                    .as_deref()
                    .is_none_or(|code| chars_within(code, MAX_ERROR_DETAIL_CODE_CHARS))
                && detail
                    .path
                    .as_deref()
                    .is_none_or(|path| chars_within(path, MAX_ERROR_DETAIL_PATH_CHARS))
        })
}

async fn internal_error_response(server: &SharedPackageBrokerServer) -> Response {
    rejection_response(
        server,
        ErrorCode::InternalError,
        "the broker could not produce a valid response",
    )
    .await
}

async fn status_handler(
    State(server): State<SharedPackageBrokerServer>,
    request: Result<Json<StatusRequest>, JsonRejection>,
) -> Response {
    match request {
        Ok(Json(request)) => broker_result(server.status(request).await),
        Err(rejection) => request_rejection(&server, rejection, ErrorCode::BadRequest).await,
    }
}

async fn cancel_handler(
    State(server): State<SharedPackageBrokerServer>,
    request: Result<Json<CancelRequest>, JsonRejection>,
) -> Response {
    match request {
        Ok(Json(request)) => broker_result(server.cancel(request).await),
        Err(rejection) => request_rejection(&server, rejection, ErrorCode::BadRequest).await,
    }
}

async fn request_rejection(
    server: &SharedPackageBrokerServer,
    rejection: JsonRejection,
    malformed_code: ErrorCode,
) -> Response {
    let status = rejection.status();
    let (code, message) = match status {
        StatusCode::PAYLOAD_TOO_LARGE => (ErrorCode::PayloadTooLarge, "request body exceeds the broker limit"),
        StatusCode::UNSUPPORTED_MEDIA_TYPE => (
            ErrorCode::UnsupportedMediaType,
            "request Content-Type must be application/json",
        ),
        _ => (malformed_code, "request body is not a valid broker document"),
    };
    rejection_response(server, code, message).await
}

async fn rejection_response(server: &SharedPackageBrokerServer, code: ErrorCode, message: &str) -> Response {
    let error = error_response(server.capabilities().await.server, code, message);
    (error_status(error.code), Json(error)).into_response()
}

fn error_response(server: ServerContext, code: ErrorCode, message: &str) -> ErrorResponse {
    ErrorResponse {
        response_kind: now_policy_api::ErrorResponseKind,
        response_version: API_VERSION_STR.into(),
        server,
        code,
        message: message.to_owned(),
        details: Vec::new(),
        validation: None,
        management: None,
    }
}

fn broker_result<T: Serialize>(result: Result<T, ErrorResponse>) -> Response {
    match result {
        Ok(response) => (StatusCode::OK, Json(response)).into_response(),
        Err(error) => (error_status(error.code), Json(error)).into_response(),
    }
}

fn error_status(code: ErrorCode) -> StatusCode {
    match code {
        ErrorCode::BadRequest | ErrorCode::MalformedDraft => StatusCode::BAD_REQUEST,
        ErrorCode::Unauthorized | ErrorCode::Unauthenticated => StatusCode::UNAUTHORIZED,
        ErrorCode::Forbidden | ErrorCode::AdministratorRequired => StatusCode::FORBIDDEN,
        ErrorCode::NotFound => StatusCode::NOT_FOUND,
        ErrorCode::Conflict | ErrorCode::UnsafePolicyPath | ErrorCode::StalePolicyStoreToken => StatusCode::CONFLICT,
        ErrorCode::PayloadTooLarge => StatusCode::PAYLOAD_TOO_LARGE,
        ErrorCode::UnsupportedMediaType => StatusCode::UNSUPPORTED_MEDIA_TYPE,
        ErrorCode::ValidationFailed
        | ErrorCode::InvalidPolicy
        | ErrorCode::UnsupportedPolicyFormat
        | ErrorCode::UnsupportedPolicyFilesystem => StatusCode::UNPROCESSABLE_ENTITY,
        ErrorCode::BrokerPaused | ErrorCode::BrokerBusy => StatusCode::SERVICE_UNAVAILABLE,
        ErrorCode::InternalError | ErrorCode::PolicyPersistenceFailed | ErrorCode::PolicyActivationFailed => {
            StatusCode::INTERNAL_SERVER_ERROR
        }
        ErrorCode::Timeout => StatusCode::GATEWAY_TIMEOUT,
        ErrorCode::UnsupportedEndpoint => StatusCode::NOT_IMPLEMENTED,
    }
}

fn health_docs(op: TransformOperation<'_>) -> TransformOperation<'_> {
    op.summary("Health check")
        .description("Returns broker readiness state.")
        .response::<200, Json<HealthResponse>>()
}

fn capabilities_docs(op: TransformOperation<'_>) -> TransformOperation<'_> {
    op.summary("Get capabilities")
        .description("Returns transports, managers, and operations supported by the broker.")
        .response::<200, Json<CapabilitiesResponse>>()
}

fn policy_docs(op: TransformOperation<'_>) -> TransformOperation<'_> {
    op.summary("Get active policy")
        .description("Returns the active parsed policy document. A 404 response means no active policy is configured.")
        .response::<200, Json<PolicyResponse>>()
        .response::<404, Json<ErrorResponse>>()
        .default_response::<Json<ErrorResponse>>()
}

fn policy_management_docs(op: TransformOperation<'_>) -> TransformOperation<'_> {
    op.summary("Get policy management state")
        .description(
            "Atomically returns configured policy state and advisory write capability. \
             Capability fields are UX guidance and are rechecked during replacement.",
        )
        .response::<200, Json<PolicyManagementResponse>>()
        .default_response::<Json<ErrorResponse>>()
}

fn policy_validation_docs(op: TransformOperation<'_>) -> TransformOperation<'_> {
    op.summary("Validate a policy draft")
        .description(
            "Authoritatively validates raw draft JSON without discarding unknown fields. \
             Validation findings are returned with HTTP 200; malformed envelopes use ErrorResponse. \
             The complete HTTP request body, including the envelope, is limited to 16 MiB \
             (16,777,216 bytes). This operational transport cap is below the schema's theoretical maximum.",
        )
        .response::<200, Json<PolicyValidationResponse>>()
        .response::<400, Json<ErrorResponse>>()
        .response::<413, Json<ErrorResponse>>()
        .default_response::<Json<ErrorResponse>>()
}

fn policy_replacement_docs(op: TransformOperation<'_>) -> TransformOperation<'_> {
    op.summary("Replace the configured policy")
        .description(
            "Reparses and revalidates the raw draft inside the write transaction, then atomically \
             commits it only when the expected opaque store token and validation receipt still match. \
             The complete HTTP request body, including the envelope, is limited to 16 MiB \
             (16,777,216 bytes). This operational transport cap is below the schema's theoretical maximum.",
        )
        .response::<200, Json<PolicyReplacementResponse>>()
        .response::<400, Json<ErrorResponse>>()
        .response::<401, Json<ErrorResponse>>()
        .response::<403, Json<ErrorResponse>>()
        .response::<409, Json<ErrorResponse>>()
        .response::<413, Json<ErrorResponse>>()
        .response::<415, Json<ErrorResponse>>()
        .response::<422, Json<ErrorResponse>>()
        .response::<500, Json<ErrorResponse>>()
        .response::<501, Json<ErrorResponse>>()
}

fn evaluate_docs(op: TransformOperation<'_>) -> TransformOperation<'_> {
    op.summary("Evaluate package operation")
        .description("Evaluates a package operation against policy without requiring elevated execution.")
        .response::<200, Json<EvaluationResponse>>()
        .response::<400, Json<ErrorResponse>>()
        .response::<413, Json<ErrorResponse>>()
        .response::<415, Json<ErrorResponse>>()
        .response::<422, Json<ErrorResponse>>()
        .response::<503, Json<ErrorResponse>>()
}

fn execute_docs(op: TransformOperation<'_>) -> TransformOperation<'_> {
    op.summary("Execute package operation")
        .description(
            "Evaluates a package operation and submits it to the implementation for execution when allowed. \
             Requests carrying the grant header are rejected with 400.",
        )
        .response::<200, Json<ExecutionResponse>>()
        .response::<400, Json<ErrorResponse>>()
        .response::<409, Json<ErrorResponse>>()
        .response::<413, Json<ErrorResponse>>()
        .response::<415, Json<ErrorResponse>>()
        .response::<422, Json<ErrorResponse>>()
        .response::<503, Json<ErrorResponse>>()
}

fn execute_grant_docs(op: TransformOperation<'_>) -> TransformOperation<'_> {
    op.summary("Execute package operation with a remote grant")
        .description(
            "Submits a package operation authorized by the grant in the required grant header. \
             The request must carry exactly one grant header and exactly one Accept header \
             whose value is application/json. These checks run before any work starts, \
             so a rejected request never consumes the grant. \
             Brokers that do not support grants return 501.",
        )
        .response::<200, Json<GrantExecutionResponse>>()
        .response::<400, Json<ErrorResponse>>()
        .response::<401, Json<ErrorResponse>>()
        .response::<403, Json<ErrorResponse>>()
        .response::<409, Json<ErrorResponse>>()
        .response::<413, Json<ErrorResponse>>()
        .response::<415, Json<ErrorResponse>>()
        .response::<422, Json<ErrorResponse>>()
        .response::<501, Json<ErrorResponse>>()
        .response::<503, Json<ErrorResponse>>()
}

fn status_docs(op: TransformOperation<'_>) -> TransformOperation<'_> {
    op.summary("Query package operation status")
        .description("Returns the current status of a previously submitted package operation.")
        .response::<200, Json<StatusResponse>>()
        .response::<400, Json<ErrorResponse>>()
        .response::<413, Json<ErrorResponse>>()
        .response::<415, Json<ErrorResponse>>()
        .response::<404, Json<ErrorResponse>>()
}

fn cancel_docs(op: TransformOperation<'_>) -> TransformOperation<'_> {
    op.summary("Cancel package operation")
        .description(
            "Requests cancelation of a previously submitted package operation. \
             Cancelation is asynchronous: poll the status endpoint until the operation reaches a terminal status.",
        )
        .response::<200, Json<CancelResponse>>()
        .response::<400, Json<ErrorResponse>>()
        .response::<413, Json<ErrorResponse>>()
        .response::<415, Json<ErrorResponse>>()
        .response::<404, Json<ErrorResponse>>()
}

#[cfg(test)]
mod tests {
    use super::{MAX_POLICY_MANAGEMENT_BODY_BYTES, openapi};

    #[test]
    fn policy_schemas_do_not_rename_existing_api_components() {
        let api = openapi();
        let schemas = &api.components.expect("OpenAPI components should exist").schemas;

        for name in [
            "Architecture",
            "CustomParameterString",
            "Decision",
            "Elevation",
            "ManagerName",
            "Operation",
            "ResourceId",
            "Scope",
            "VersionString",
        ] {
            assert!(
                schemas.contains_key(name),
                "existing API component {name} should remain"
            );
            assert!(
                schemas.contains_key(&format!("PolicyModel{name}")),
                "embedded policy component {name} should be namespaced"
            );
            assert!(
                !schemas.contains_key(&format!("{name}2")),
                "component collision must not rename {name}"
            );
        }

        assert!(schemas.contains_key("PolicyFormatVersion"));
        assert!(schemas.contains_key("PolicyModelPolicyFormatVersion"));
        assert!(!schemas.contains_key("PolicyFormatVersion2"));
    }

    #[test]
    fn policy_openapi_documents_structured_errors_for_other_statuses() {
        let api = serde_json::to_value(openapi()).expect("OpenAPI should serialize");
        let responses = &api["paths"]["/v1/policy"]["get"]["responses"];

        assert_eq!(
            responses["default"]["content"]["application/json"]["schema"]["$ref"],
            "#/components/schemas/ErrorResponse"
        );
        assert_eq!(
            responses["404"]["content"]["application/json"]["schema"]["$ref"],
            "#/components/schemas/ErrorResponse"
        );
    }

    #[test]
    fn policy_replacement_openapi_documents_unsupported_media_type() {
        let api = serde_json::to_value(openapi()).expect("OpenAPI should serialize");
        let response = &api["paths"]["/v1/policy"]["put"]["responses"]["415"];

        assert_eq!(
            response["content"]["application/json"]["schema"]["$ref"],
            "#/components/schemas/ErrorResponse"
        );
    }

    #[test]
    fn package_operation_openapi_documents_transport_rejections() {
        let api = serde_json::to_value(openapi()).expect("OpenAPI should serialize");

        for path in [
            "/v1/package-operations/evaluate",
            "/v1/package-operations/execute",
            "/v1/package-operations/get-status",
            "/v1/package-operations/cancel",
        ] {
            for status in ["413", "415"] {
                assert_eq!(
                    api["paths"][path]["post"]["responses"][status]["content"]["application/json"]["schema"]["$ref"],
                    "#/components/schemas/ErrorResponse",
                    "missing structured {status} response for {path}"
                );
            }
        }
    }

    #[test]
    fn policy_openapi_preserves_nullable_optional_document_fields() {
        let api = serde_json::to_value(openapi()).expect("OpenAPI should serialize");
        assert!(
            !api.to_string().contains("\"nullable\""),
            "OpenAPI 3.1 schemas must not use the legacy nullable keyword"
        );
        for pointer in [
            "/components/schemas/PolicyManagementSnapshotFields/properties/Policy/anyOf",
            "/components/schemas/PolicyValidationResultFields/properties/CanonicalDraft/anyOf",
        ] {
            let variants = api
                .pointer(pointer)
                .and_then(serde_json::Value::as_array)
                .unwrap_or_else(|| panic!("missing nullable variants at {pointer}"));
            assert!(
                variants.iter().any(|variant| {
                    variant.get("type").and_then(serde_json::Value::as_str) == Some("null")
                        || variant
                            .get("enum")
                            .and_then(serde_json::Value::as_array)
                            .is_some_and(|values| values.iter().any(serde_json::Value::is_null))
                }),
                "{pointer} should retain an explicit null variant"
            );
        }
    }

    #[test]
    fn policy_openapi_uses_nullable_scalar_boolean_match_conditions() {
        let api = serde_json::to_value(openapi()).expect("OpenAPI should serialize");
        for property_name in [
            "Interactive",
            "SkipHashCheck",
            "PreRelease",
            "HasCustomParameters",
            "HasCustomInstallLocation",
            "HasPrePostCommands",
            "HasKillBeforeOperation",
            "HasUninstallPrevious",
        ] {
            let property = &api["components"]["schemas"]["PolicyModelPolicyRule"]["properties"]["Match"]["properties"]
                [property_name];
            let types = property["type"]
                .as_array()
                .unwrap_or_else(|| panic!("PolicyMatch.{property_name} should have an OpenAPI 3.1 type union"));

            assert!(types.iter().any(|value| value == "boolean"));
            assert!(types.iter().any(|value| value == "null"));
            assert!(property.get("items").is_none());
            assert!(property.get("maxItems").is_none());
            assert!(property.get("uniqueItems").is_none());
        }
    }

    // oracle: contract Devolutions/devolutions-gateway@8dd59fddce71:crates/agent-channel-proto/CONTRACT.package-management.md §broker-grant-errors
    #[test]
    fn grant_execution_openapi_requires_the_grant_header_and_documents_rejections() {
        let api = serde_json::to_value(openapi()).expect("OpenAPI should serialize");
        let operation = &api["paths"]["/v1/package-operations/execute-grant"]["post"];

        let parameters = operation["parameters"].as_array().expect("parameters should exist");
        let grant = parameters
            .iter()
            .find(|parameter| parameter["name"] == "X-Devolutions-Package-Grant")
            .expect("the grant header should be declared");
        assert_eq!(grant["in"], "header");
        assert_eq!(grant["required"], true);

        assert_eq!(
            operation["responses"]["200"]["content"]["application/json"]["schema"]["$ref"],
            "#/components/schemas/GrantExecutionResponse"
        );
        for status in ["400", "401", "403", "409", "413", "415", "422", "501", "503"] {
            assert_eq!(
                operation["responses"][status]["content"]["application/json"]["schema"]["$ref"],
                "#/components/schemas/ErrorResponse",
                "missing structured {status} response"
            );
        }
    }

    #[test]
    fn policy_openapi_exposes_management_request_body_limit() {
        let api = serde_json::to_value(openapi()).expect("OpenAPI should serialize");

        for pointer in [
            "/paths/~1v1~1policy~1validate/post/x-max-request-body-bytes",
            "/paths/~1v1~1policy/put/x-max-request-body-bytes",
        ] {
            assert_eq!(
                api.pointer(pointer),
                Some(&serde_json::json!(MAX_POLICY_MANAGEMENT_BODY_BYTES)),
                "missing management request-body limit at {pointer}"
            );
        }
    }
}
