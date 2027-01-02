# Risk limits

Set the limits that every order on an account must pass.

*Applies to version 0.7. Last reviewed 2 January 2027.*

## Who this is for

Owners and administrators can change limits. Anyone who can trade can turn on the kill switch.

## Before you start

Create a paper account first.

## Steps

1. Open **Risk limits** and choose the account.
2. Change a limit and choose **Save limits**.
3. In an emergency, choose **Stop all trading**.

![Risk limits page with the kill switch and eight limits](../../assets/screenshots/risk-management/risk-limits.jpg)

*Default limits on a new account. Captured from version 0.7 running with live Coinbase Exchange prices and a test account.*

## Controls

| Control | What it does |
| --- | --- |
| Stop all trading | Cancels open orders, refuses new ones and pauses the account's bot. It does not sell your positions. |
| Allow trading again | Owners and administrators only. |
| Daily loss limit | Compares account value with the first value recorded that UTC day. Buying is allowed again if the loss becomes smaller than the limit. |
| Drawdown limit | Compares account value with its highest recorded value. |
| Oldest usable price | Orders are refused when the price is older than this. |

## What to expect

New limits apply to the next order. Orders already waiting are checked again before they fill, and cancelled if they now break a limit. When a loss limit is reached you can still sell, and stop orders still work, so you are not trapped in a position.

## Common errors

| Message | Meaning |
| --- | --- |
| must be between | The value is outside the system bounds. Limits cannot be switched off. |
| Someone else changed these limits | Reload the page and make your change again. |

## Troubleshooting

If an order is refused, read each reason under the order in **Paper trading**.

## Security and privacy

The risk engine runs on the server, separately from strategies. Each change is written to the audit log with the old and new values.

## Questions

**Do the limits close positions for me?** No. They stop new risk. Selling is your decision.

**How often is value checked?** About every 30 seconds while you hold a position, and with each order.

## Related guides

- [Alerts](alerts.md)
- [Paper trading](paper-trading.md)
- [Team and security](team-and-security.md)
