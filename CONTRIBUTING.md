# Contributing to AbyssEngine

Thank you for helping build AbyssEngine. This page says what a contribution needs to be accepted. Everyone taking part follows the [Code of Conduct](CODE_OF_CONDUCT.md), and security issues are reported privately, as [SECURITY.md](SECURITY.md) describes, never in a public issue.

## Before you start

- **Bugs**: open an issue with the version, the platform, what you did, what you expected and what happened. A small project that shows the bug helps most.
- **Features and larger changes**: open an issue to discuss it before writing the code, so your time is not spent on something that will not be merged.
- **Small fixes** (a typo, a wrong comment, an obvious bug with a test) can go straight to a pull request.

## Building and testing

The [README](README.md#building-the-engine-from-source) says what you need and how to build. Before you open a pull request, run everything in one command:

```powershell
./tools/build.ps1
```

It checks the Rust code's formatting, runs clippy with every warning an error, checks its doc links, and builds and tests both the Rust and the C# sides. Every test must pass.

## What a pull request needs

- **It follows the existing code style.** Read the code around your change and write like it: the same naming, the same structure, the same way of handling errors. The C# build treats warnings as errors and enforces the code style (`dotnet/Directory.Build.props`); Rust is formatted with `cargo fmt` (`rust/rustfmt.toml`) and must pass clippy with no warnings. Comments say why the code is as it is, not what it does. Text is written in American English.
- **It is covered by tests** where that is possible and needed. A bug fix comes with a test that fails without the fix. A new feature comes with tests of what it does, including the ways it can fail. A change to how something looks in the editor is tested in the editor's own test projects where the panels can be driven.
- **It does one thing.** Several unrelated changes are several pull requests.
- **It adds a line to [CHANGELOG.md](CHANGELOG.md)** when a game developer would notice it: one short line under `## Unreleased`, saying what changed as a commit title would, never a paragraph. A change that breaks a game's code goes under Breaking and says what to write instead.
- **Its description says what changed and why**, and how you tested it.
- **No co-author trailers.** Commits must not carry `Co-authored-by` lines, for people or for tools. The pull request's author answers for the whole change.

## AI-assisted contributions

Using AI tools to write code, tests or documentation is allowed. The rules above apply to that work as to any other: it follows the existing code style, it is covered by tests where possible and needed, and it carries no co-author trailers. You are responsible for every line you submit: read it, understand it, and be ready to explain and change it in review.

## Your contributions

Unless you explicitly state otherwise, any contribution intentionally submitted for inclusion in the work by you, as defined in the Apache-2.0 license, shall be dual licensed under [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE), as the rest of the repository is, without any additional terms or conditions.
