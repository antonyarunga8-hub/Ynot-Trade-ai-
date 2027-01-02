# Academy lessons

The app shows these files as lessons. Their questions are in [Academy.cs](../../src/Ynot.Domain/Academy.cs), and the [Academy guide](../user-guides/academy.md) explains how learners use them.

| Order | Lesson | Level of its topics |
| --- | --- | --- |
| 1 | [Before you trade](before-you-trade.md) | 0 |
| 2 | [What a trade really costs](trading-costs.md) | 1 |
| 3 | [Losses and drawdown](losses-and-drawdown.md) | 4 |
| 4 | [Position sizing](position-sizing.md) | 4 |

## Changing a lesson

1. Keep the details line under the title in the same form. The app reads the level, length and version from it.
2. Raise the version when the meaning changes, and update the date. Open checks are then replaced with new questions.
3. If you rename a section, rename it in `Academy.cs` too. A test fails when a question points to a missing section.
4. Cite only sources you have opened. List them under **Sources**.
5. Open a pull request. A person must approve the text before it is published.

## Review status

The lessons were drafted with AI on 2 January 2027 and checked against their sources. No trading professional has reviewed them yet.
