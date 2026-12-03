//! Reading bypass requests, which may leave the choice of source to the manager.

use now_policy_eval::{
    Architecture, BadRequest, BypassReading, CustomInstallLocation, CustomParameters, Elevation, InstallerArguments,
    InstallerArgumentsMode, KillBeforeOperation, Manager, Operation, PrePostCommands, Request, Scope, Source,
    read_bypass,
};
use rstest::rstest;

use crate::common::{request, source_named};

/// A non-elevated request through `manager` for `id` that names no source.
fn without_source(operation: &str, manager: &str, id: &str) -> Request {
    let mut request = request(operation, manager, "unused", id);
    request.source = None;
    request
}

fn elevated(mut request: Request) -> Request {
    request.elevation = Elevation::Elevated;
    request
}

fn with(mut request: Request, change: fn(&mut Request)) -> Request {
    change(&mut request);
    request
}

fn readable(source: Option<&str>) -> Result<BypassReading, BadRequest> {
    Ok(BypassReading::Readable {
        source: source.map(|name| Source { name: name.to_owned() }),
    })
}

const UNREADABLE: Result<BypassReading, BadRequest> = Ok(BypassReading::Unreadable);

#[rstest]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
#[case::winget_install(request("Install", "Winget", "winget", "Contoso.Tool"), "winget")]
#[case::chocolatey_update_elevated(elevated(request("Update", "Chocolatey", "chocolatey", "git")), "chocolatey")]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §reading
// oracle: contract policies/CONTRACT.policy.md §managers
// The rule on elevated requests concerns only requests without `Source`.
#[case::powershell7_install_elevated(elevated(with(request("Install", "PowerShell7", "PSGallery", "Pester"), |r| r.scope = Some(Scope::Machine))), "PSGallery")]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-powershell
#[case::powershell_install_elevated_without_scope(
    elevated(request("Install", "PowerShell", "PSGallery", "Pester")),
    "PSGallery"
)]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §managers
// A reading that names the only source name compares `Source.Name` with it ignoring ASCII case.
#[case::npm_source_name_in_another_case(request("Install", "Npm", "NPM", "left-pad"), "NPM")]
fn bypass_request_with_source_is_read_with_its_own(#[case] subject: Request, #[case] source: &str) {
    assert_eq!(read_bypass(&subject), readable(Some(source)));
}

#[rstest]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §reading
#[case::source_name_ending_with_white_space(request("Install", "Winget", "winget ", "Contoso.Tool"))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-winget
#[case::winget_source_name_not_plain(request("Update", "Winget", "win/get", "Contoso.Tool"))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-npm
#[case::npm_another_source_name(request("Install", "Npm", "yarn", "left-pad"))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-vcpkg
#[case::vcpkg_triplet_other_than_source_name(request("Install", "Vcpkg", "x64-windows", "zlib:x86-windows"))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §managers
#[case::manager_without_command(request("Install", "Apt", "main", "git"))]
fn bypass_request_with_source_is_unreadable_when_its_package_request_is(#[case] subject: Request) {
    assert_eq!(read_bypass(&subject), UNREADABLE);
}

#[rstest]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-npm
#[case::npm_install("Install", "Npm", "left-pad", "npm")]
#[case::npm_uninstall("Uninstall", "Npm", "left-pad", "npm")]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-bun
#[case::bun_update("Update", "Bun", "left-pad", "Bun")]
#[case::bun_uninstall("Uninstall", "Bun", "left-pad", "Bun")]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-cargo
#[case::cargo_install("Install", "Cargo", "ripgrep", "crates.io")]
#[case::cargo_uninstall("Uninstall", "Cargo", "ripgrep", "crates.io")]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-pip
#[case::pip_update("Update", "Pip", "requests", "pip")]
#[case::pip_uninstall("Uninstall", "Pip", "requests", "pip")]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-dotnet
#[case::dotnet_install("Install", "Dotnet", "dotnet-ef", "nuget.org")]
#[case::dotnet_update("Update", "Dotnet", "dotnet-ef", "nuget.org")]
fn bypass_request_without_source_is_read_with_the_only_source_name_of_its_manager(
    #[case] operation: &str,
    #[case] manager: &str,
    #[case] id: &str,
    #[case] source: &str,
) {
    assert_eq!(
        read_bypass(&without_source(operation, manager, id)),
        readable(Some(source))
    );
}

#[rstest]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
#[case::winget_install(without_source("Install", "Winget", "Contoso.Tool"))]
#[case::winget_update_elevated(elevated(without_source("Update", "Winget", "Contoso.Tool")))]
#[case::winget_uninstall(without_source("Uninstall", "Winget", "Contoso.Tool"))]
#[case::chocolatey_install_elevated(elevated(without_source("Install", "Chocolatey", "git")))]
#[case::chocolatey_uninstall_elevated(elevated(without_source("Uninstall", "Chocolatey", "git")))]
#[case::powershell_install(without_source("Install", "PowerShell", "Az"))]
// The rule on elevated requests without `Source` concerns installs and updates only.
#[case::powershell7_uninstall_elevated(elevated(without_source("Uninstall", "PowerShell7", "Az")))]
// Dotnet's reading names the only source name of an Install or Update, not of an Uninstall.
#[case::dotnet_uninstall(without_source("Uninstall", "Dotnet", "dotnet-ef"))]
#[case::scoop_install(without_source("Install", "Scoop", "git"))]
#[case::scoop_uninstall(without_source("Uninstall", "Scoop", "git"))]
#[case::vcpkg_install(without_source("Install", "Vcpkg", "zlib"))]
// The case that compares the triplet with `Source.Name` tests `Source.Name`, so it does not apply.
#[case::vcpkg_install_with_features_and_triplet(without_source("Install", "Vcpkg", "zlib[core,bzip2]:arm64-windows"))]
#[case::vcpkg_uninstall_with_triplet(without_source("Uninstall", "Vcpkg", "zlib:x64-windows"))]
fn bypass_request_without_source_leaves_the_source_to_the_manager(#[case] subject: Request) {
    assert_eq!(read_bypass(&subject), readable(None));
}

#[rstest]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// These managers read an elevated request with `Source` and `Scope` `Machine`, so the rule on elevated requests without `Source` alone decides.
fn bypass_install_or_update_without_source_that_runs_elevated_is_unreadable(
    #[values(Operation::Install, Operation::Update)] operation: Operation,
    #[values(Manager::PowerShell, Manager::PowerShell7)] manager: Manager,
) {
    let mut subject = elevated(without_source(operation.as_str(), manager.as_str(), "Contoso.Tool"));
    subject.scope = Some(Scope::Machine);
    assert_eq!(read_bypass(&subject), UNREADABLE);
}

#[rstest]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §reading
// oracle: contract policies/CONTRACT.policy.md §manager-chocolatey
#[case::chocolatey_machine_scope_non_elevated(without_source("Install", "Chocolatey", "git"))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §reading
#[case::dotnet_id_starting_with_dash(without_source("Uninstall", "Dotnet", "-dotnet-ef"))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-winget
#[case::winget_id_with_batch_character(without_source("Uninstall", "Winget", "Contoso%Tool"))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-npm
#[case::npm_id_not_a_registry_name(without_source("Install", "Npm", "-left-pad"))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-scoop
#[case::scoop_id_starting_with_dash(without_source("Install", "Scoop", "-git"))]
#[case::scoop_no_upgrade(with(without_source("Update", "Scoop", "git"), |r| r.opt_ins.no_upgrade = true))]
#[case::scoop_version(with(without_source("Install", "Scoop", "git"), |r| r.package.version = Some("2.44.0".to_owned())))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-vcpkg
#[case::vcpkg_uninstall_elevated(elevated(without_source("Uninstall", "Vcpkg", "zlib")))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §managers
#[case::manager_without_command(without_source("Uninstall", "Apt", "git"))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §reading
// oracle: contract policies/CONTRACT.policy.md §manager-powershell
#[case::powershell_uninstall_elevated_without_scope(elevated(without_source("Uninstall", "PowerShell", "Pester")))]
fn bypass_request_without_source_is_unreadable_when_a_case_on_its_other_members_holds(#[case] subject: Request) {
    assert_eq!(read_bypass(&subject), UNREADABLE);
}

#[rstest]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-powershell
#[case::powershell_id_with_bracket(without_source("Uninstall", "PowerShell", "Az[1]"))]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
// oracle: contract policies/CONTRACT.policy.md §manager-vcpkg
#[case::vcpkg_id_not_a_port_spec(without_source("Install", "Vcpkg", "ZLib"))]
#[case::vcpkg_empty_triplet(without_source("Uninstall", "Vcpkg", "zlib:"))]
fn bypass_request_without_source_is_unreadable_when_the_package_id_half_of_a_joined_case_holds(
    #[case] subject: Request,
) {
    // Each of these readings joins a test of `Source.Name` and a test of `Package.Id` with "or" in one case.
    // The test of `Package.Id` is read as a case of its own that tests only other members, so it still applies.
    assert_eq!(read_bypass(&subject), UNREADABLE);
}

#[rstest]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
#[case::digits_and_letters("7zip")]
#[case::underscore_dash_and_dot("my_app-1.0")]
#[case::two_dots("a..b")]
fn scoop_bypass_request_without_source_passes_an_app_name(#[case] id: &str) {
    assert_eq!(read_bypass(&without_source("Install", "Scoop", id)), readable(None));
}

#[rstest]
// oracle: contract policies/CONTRACT.wire.md §bypass-reading
#[case::bucket_and_app("extras/git")]
#[case::plus("notepad++")]
#[case::version("git@2.44.0")]
#[case::three_dots("a...b")]
#[case::trailing_dot("git.")]
#[case::manifest_file("git.json")]
#[case::manifest_file_in_another_case("Git.JSON")]
#[case::manifest_url("https://example.test/git.json")]
fn scoop_bypass_request_without_source_is_unreadable_unless_its_id_is_an_app_name(#[case] id: &str) {
    assert_eq!(read_bypass(&without_source("Uninstall", "Scoop", id)), UNREADABLE);
}

#[test]
fn bypass_request_may_ask_for_no_upgrade() {
    // oracle: contract policies/CONTRACT.wire.md §bypass
    let subject = with(without_source("Install", "Winget", "Contoso.Tool"), |r| {
        r.opt_ins.no_upgrade = true;
    });
    assert!(subject.is_well_formed_bypass());
    assert_eq!(read_bypass(&subject), readable(None));
}

#[rstest]
// oracle: contract policies/CONTRACT.wire.md §bypass
#[case::uninstall_with_source(request("Uninstall", "Winget", "winget", "Contoso.Tool"))]
#[case::interactive(with(without_source("Install", "Winget", "Contoso.Tool"), |r| r.opt_ins.interactive = true))]
#[case::skip_hash_check(with(without_source("Install", "Winget", "Contoso.Tool"), |r| r.opt_ins.skip_hash_check = true))]
#[case::custom_install_location(with(without_source("Install", "Winget", "Contoso.Tool"), |r| r.opt_ins.custom_install_location = Some(CustomInstallLocation { path: r"C:\Tools".to_owned() })))]
#[case::custom_parameters(with(without_source("Install", "Winget", "Contoso.Tool"), |r| r.opt_ins.custom_parameters = Some(CustomParameters { values: vec!["--silent".to_owned()] })))]
#[case::installer_arguments(with(without_source("Install", "Winget", "Contoso.Tool"), |r| r.opt_ins.installer_arguments = Some(InstallerArguments { arguments: "/quiet".to_owned(), mode: InstallerArgumentsMode::Append })))]
#[case::pre_post_commands(with(without_source("Install", "Winget", "Contoso.Tool"), |r| r.opt_ins.pre_post_commands = Some(PrePostCommands { pre: Some("echo".to_owned()), post: None })))]
#[case::uninstall_previous(with(without_source("Install", "Winget", "Contoso.Tool"), |r| r.opt_ins.uninstall_previous = true))]
#[case::kill_before_operation(with(without_source("Install", "Winget", "Contoso.Tool"), |r| r.opt_ins.kill_before_operation = Some(KillBeforeOperation { processes: vec!["tool.exe".to_owned()] })))]
#[case::architecture(with(without_source("Install", "Winget", "Contoso.Tool"), |r| r.package.architecture = Some(Architecture::X64)))]
// oracle: contract policies/CONTRACT.wire.md §bypass
// oracle: contract policies/CONTRACT.wire.md §package-request
#[case::machine_scope_non_elevated(with(without_source("Install", "Winget", "Contoso.Tool"), |r| r.scope = Some(Scope::Machine)))]
#[case::user_scope_elevated(elevated(with(without_source("Install", "Winget", "Contoso.Tool"), |r| r.scope = Some(Scope::User))))]
#[case::empty_source_name(request("Install", "Winget", "", "Contoso.Tool"))]
#[case::source_name_over_128_bytes(with(without_source("Update", "Winget", "Contoso.Tool"), |r| r.source = source_named(&"s".repeat(129))))]
fn malformed_bypass_request_is_bad_request(#[case] subject: Request) {
    assert!(!subject.is_well_formed_bypass());
    assert_eq!(read_bypass(&subject), Err(BadRequest));
}
