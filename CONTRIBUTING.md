# Contributing to RC3PO.Barcode

Thanks for helping. Bug reports, a symbology or output you need, a doc fix or a pull request are all welcome, from a
typo to a new encoder.

## Report a bug or ask for a feature

[Open an issue](https://github.com/Renancp01/RC3PO.Barcode/issues/new/choose). For a bug, the quickest fix starts with
the content you encoded, the symbology and output, the package version and the runtime. A symbol that does not scan is
worth a photo or the generated file.

Security problems: do not open a public issue; use the repository's
[private vulnerability reporting](https://github.com/Renancp01/RC3PO.Barcode/security/advisories/new).

## Send a pull request

1. Fork the repository and create a branch from `main` (`fix/ean8-check-digit`, `feat/micro-qr`). Nobody pushes to
   `main` directly.
2. Build and test: you need the .NET 11 SDK and the .NET 8, 9 and 10 runtimes.

   ```bash
   dotnet build RC3PO.Barcode.slnx
   dotnet test RC3PO.Barcode.slnx
   ```

3. Add or update tests with the change. Encoders are checked by decoding their output, so a new symbology needs a
   round-trip test.
4. Add a line under `[Unreleased]` in [CHANGELOG.md](CHANGELOG.md): **Added**, **Changed** or **Fixed**.
5. Open the pull request and fill in the template. Every pull request needs the maintainer's review before it merges.

Some checks fail the build on purpose (public API list, golden files, README snippets). The table in
[Building and contributing](README.md#building-and-contributing) says what each one means and how to fix it.

## Versions

The project follows [Semantic Versioning](https://semver.org/): a change that breaks the public API raises the major
version, a compatible feature raises the minor version and a fix raises the patch version. Say in the pull request
which one your change is; the maintainer picks the version when releasing.

## Releasing (maintainers)

A release is a pull request that raises the version; merging it publishes.

1. Make sure `## [Unreleased]` in [CHANGELOG.md](CHANGELOG.md) lists the changes.
2. Run `scripts/prepare-release.sh <version>` (for example `0.1.1`). It moves `[Unreleased]` to the new version, sets the
   footer links of the CHANGELOG and `<Version>` in `Directory.Build.props`. It commits nothing.
3. Review the diff and open the pull request. If the package public API changed, also move the entries of
   `PublicAPI.Unshipped.txt` to `PublicAPI.Shipped.txt`.
4. After the merge, the Release workflow waits for the maintainer's approval in the `nuget` environment, then publishes
   to NuGet and creates the `v<version>` tag and the GitHub Release. A merge that does not change the version releases
   nothing.

## Style

- Code, comments, commit messages and documentation are in English.
- Keep to the style of the surrounding code; the build treats warnings as errors.
- Public members need an XML doc comment.
- The core package has no dependencies: do not add one.
