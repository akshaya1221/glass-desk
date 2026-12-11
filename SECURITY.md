# Security policy

## Supported version

Security fixes are provided for the latest release on the default branch.

## Reporting a vulnerability

Please do not disclose a suspected vulnerability in a public issue. Use GitHub's private vulnerability reporting feature for this repository. Include affected versions, reproduction steps, impact, and any suggested remediation.

If private reporting is not enabled yet, contact the repository owner privately and wait for an acknowledgement before public disclosure.

## Security properties

- The project has no third-party package dependencies.
- Network requests are limited to the Open-Meteo forecast and geocoding HTTPS endpoints.
- Settings deserialization is limited to a 1 MiB local file.
- Runtime data is kept under the current user's local application-data directory.
- Secret files, certificates, generated binaries, runtime settings, and test artifacts are excluded by `.gitignore`.

Release binaries should be built from a reviewed commit and code-signed before distribution.
