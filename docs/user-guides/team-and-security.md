# Team and security

Invite people, choose their roles and review what happened.

*Applies to version 0.4. Last reviewed 2 January 2027.*

## Who this is for

Owners and administrators.

## Before you start

You need the owner or administrator role.

## Steps

1. Open **Team** and enter the person's email and role.
2. Choose **Create invitation** and copy the code.
3. Send them the code yourself. It is shown once and works for 7 days.
4. Open **Audit log** to review activity.

![Audit log with time, person, action and details for each entry](../../assets/screenshots/administration/audit-log.jpg)

*The audit log. Captured from version 0.4 running with live Coinbase Exchange prices and a test account.*

## Controls

| Control | What it does |
| --- | --- |
| Viewer | Reads everything except the team and audit pages. |
| Analyst | Also runs backtests. |
| Trader | Also places paper orders and can turn on the kill switch. |
| Administrator | Also changes limits, invites people and reads the audit log. |
| Owner | Same rights as an administrator. Given to whoever creates the organization. |

## What to expect

The new member appears under **Members** after they register with the code.

## Common errors

| Message | Meaning |
| --- | --- |
| Your role does not allow this | Ask an administrator. |
| Enter a valid email address | Check for spaces or missing parts. |

## Troubleshooting

Roles cannot be changed and members cannot be removed in the app yet.

## Security and privacy

The database itself separates organizations, in addition to the checks in the application. The application has no permission to edit or delete audit entries.

## Questions

**Is the invitation emailed?** No. Email sending is not set up yet.

**Does the audit log show every entry?** The page shows the latest 200. Older entries stay in the database.

## Related guides

- [Getting started](getting-started.md)
- [Risk limits](risk-limits.md)
