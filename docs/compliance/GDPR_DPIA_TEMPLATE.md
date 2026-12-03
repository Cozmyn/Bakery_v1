# GDPR / DPIA template - Bakery AI Advisor

## Processing summary

The Bakery AI Advisor processes production events, operator/user account data, audit logs, recommendation feedback, and quality-related evidence. It is advisory-only and does not control equipment.

## Personal data categories

- User account email, role, status, authentication/session metadata.
- Audit trail actor email/role/IP for mutating requests.
- Recommendation workflow comments and feedback where users may identify themselves or operational decisions.
- Optional enterprise identity-provider subject IDs when OIDC/SSO is enabled.

## Lawful basis to confirm with customer DPO

- Legitimate interest for operational quality monitoring and system security.
- Legal obligation or contractual quality-compliance requirements where applicable.
- Employment/workplace monitoring basis must be reviewed locally.

## Controls implemented in product

- Role-based access control.
- HttpOnly refresh-token cookies.
- Session revocation.
- CSRF protection.
- Audit logs with hash-chain integrity fields.
- Production fail-fast checks for unsafe defaults.
- Advisory-only AI boundary.

## Retention policy to approve

| Data | Default recommendation | Customer decision |
|---|---:|---|
| Security/session events | 90-180 days | TBD |
| Audit logs | 1-7 years depending on regulatory need | TBD |
| AI recommendation evidence | product validation lifecycle + audit retention | TBD |
| Production telemetry | partitioned archive policy | TBD |
| User accounts | active employment + defined retention | TBD |

## Subject-rights process

1. Identify all records linked to a user email/external subject.
2. Export user account, session, and audit records.
3. Pseudonymise operational audit actor fields where deletion conflicts with legal audit retention.
4. Record the DSAR decision and legal basis.

## Open decisions before go-live

- Data controller/processor roles.
- Cross-border transfer assessment if cloud services are used.
- Audit-log retention and pseudonymisation rules.
- Whether operator comments are allowed to include names or free-text personal data.
