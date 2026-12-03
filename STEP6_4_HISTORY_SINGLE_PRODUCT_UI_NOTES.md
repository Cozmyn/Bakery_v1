# Step 6.4 - AI Advisor history, one-product view, and clearer technologist advice

## Main changes

- Advice is no longer deleted when Create exact advice is pressed with force enabled.
- Previous exact advice remains available in Advice history for this production.
- Advice creation now defaults to the active production run, so the Advisor does not mix advice from different products in the same production view.
- The AI Advisor page is now full width. The unused right-side panel was removed.
- The active production card now shows the product label and line/run reference instead of only a GUID.
- Each advice card now shows:
  - exact measure
  - suggested action
  - expected benefit
  - decision basis
  - trust rate explanation
  - quick specialist feedback buttons
- Added a Production line understanding section describing how P1, proofer, oven, cooler/freezer, VIES and packaging are connected.

## Important behavior

Generic advice remains hidden. Feedback is available only for exact practical advice with stored target values/ranges.

The Advisor still does not control machines. It gives decision-support advice for specialists.
