# Reporting a vulnerability

Submit sensitive reports through [GitHub private vulnerability reporting](https://github.com/KamilCoolas/DRNumber.NET/security/advisories/new). Include the affected library and SDK versions, the input or minimal reproducer, expected and observed behavior, and the impact. Remove credentials and unrelated personal data from attachments.

For guidance on processing untrusted numerical input, see [resource limits](docs/RESOURCE-LIMITS.md).

The beta.3 candidate adds bounded parsing and controlled exact streams. For
untrusted requests, enforce message limits before JSON decoding and choose
explicit parsing and state budgets. These are structural admission controls;
use separate process isolation, concurrency and time controls when required.
Individual BCL operations may be non-interruptible.
