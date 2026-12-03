# Step 4 update - AI Advisor page redesign

Plain-language summary:
- Redesigned the AI Advisor tab to show useful production advice first.
- Moved technical readiness, LLM, sensor API, data-contract, and governance details into Advanced diagnostics.
- Added user-friendly cards for current production, trust foundation, specialist learning, and recommended actions.
- Recommendation cards now show trust rate, suggested action, expected benefit, and feedback buttons.
- Added a clear section for the production goals: P1/P2/P3 dimensions, proofer, oven, cooler/freezer, VIES defects, box weight, and waste.
- Kept admin actions available, but hidden under Advanced diagnostics.

What changed for users:
- The page is shorter.
- The first thing shown is what the user should do.
- Limitations and technical checks are no longer the main content.
- Specialists can give feedback directly from the advice card.

Validation note:
- A full frontend typecheck could not be completed because npm dependencies are not included in the ZIP and could not be installed here.
- The edited AI Advisor file was checked with TypeScript enough to confirm no new local syntax/type errors except missing external React dependencies.
