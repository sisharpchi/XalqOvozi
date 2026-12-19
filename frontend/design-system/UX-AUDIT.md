# XalqOvozi redesign review

## Tasks and evidence

Tested against the local HTTPS demo with its own PostgreSQL database, synthetic media and seven seeded accounts. Chromium exercised the original seven browser scenarios on desktop and in a separate phone-width run (390 × 844, touch emulation on the main page, secondary staff windows resized to 390). Checked layout width at 320, 390, 768, 1024 and 1440. Captured desktop and phone comparisons before creating new test records.

| Screen | What the visitor needs first | Evidence |
| --- | --- | --- |
| Home | Send or track an appeal | Both actions take one activation, staff entry is in the header |
| Submit | Enter contact details, record, consent | Three numbered steps. Recorded audio and camera clips and uploaded video after simulated denial |
| Receipt and tracking | Save the two credentials, retrieve a reply | Read both values, submitted them on the tracking screen and checked that the citizen name was absent |
| Sign-in | Enter credentials | Signed in with all seven accounts and verified the assigned sections |
| Dashboard | Find the next queue for this role | Tested manual routing and live updates, kept overdue counts separate from the four exclusive status groups |
| Queue | Find a record and return to the same filters | Exercised invalid dates, video filtering, reset, search and navigation back from detail |
| Appeal | Review the recording and act within scope | Routed, accepted, assigned, started, answered and closed. Verified unauthorized media requests were denied |
| Organizations and staff | Locate a recipient or account and edit it | Created a recipient and account, reset credentials, disabled the account and checked session invalidation |

## Findings and limits

- **Fixed, WCAG 2.4.3.** At 390px, Escape dismissed the staff editor but lost keyboard focus. Closing the native dialog before React removes it restores focus to the selected edit button. The phone navigation test exercises this after searching the directory.
- **Fixed, LAW-PARETO.** At 390px the initial design put the search field below the first 844px viewport. Collapsing the organization chart and aligning totals beside counts brought the field into view.
- **Fixed, LAW-WORKING-MEMORY.** A return from appeal detail used to discard the queue query. The in-app return link now carries the filters and page.
- **Retained constraints.** The kiosk clears private drafts on inactivity and uses a 15-second warning. No persistent drafts or timeout changes were introduced. Review timing with accessibility users before deployment. Recipient selection still uses the native list and may be slower with large directories.
- **Not checked.** Physical devices, real camera and microphone hardware, Safari, screen readers, high zoom across every screen, alternate OS fonts, and real user completion times. Automated checks cannot establish WCAG conformance.

The 24 axe scans returned zero violations for the selected WCAG A/AA rules. Screens at both 390px and 1440px included home, submission, recording, tracking, sign-in, dashboard, expanded filters, detail, organizations, staff and both editor dialogs. The palette generator passed all contrast checks. Its advisory about 16px base text is addressed with 19px instructions and long reply text.

## Fntasy UX rules

| Rule | Result | Ground |
| --- | --- | --- |
| LAW-PRAGNANZ | Pass | Four main dashboard groups comprise navigation, heading, summary and queue |
| LAW-PROXIMITY | Pass | Labels use 4–8px gaps, field groups typically 16–20px |
| LAW-SIMILARITY | Pass | Consistent primary actions and arrow marks for drill-downs |
| LAW-COMMON-REGION | Pass | Advanced filters share a background above their submit button |
| LAW-CONNECTEDNESS | Pass | Progress and history connectors link related steps only |
| LAW-COGNITIVE-LOAD | Pass | Extra filters are disclosed on request |
| LAW-WORKING-MEMORY | Pass | Queue filters survive the detail return and confirmation repeats citizen data |
| LAW-MILLER | Pass | Two receipt credentials can be copied together |
| LAW-CHUNKING | Pass | Three stages split intake, recording and confirmation |
| LAW-SELECTIVE-ATTENTION | Pass | Date errors sit in the filter form and identify the end date |
| LAW-VON-RESTORFF | Pass | The role-specific queue is the sole filled dashboard action |
| LAW-SERIAL-POSITION | Pass | Dashboard and appeals lead every staff menu |
| LAW-ZEIGARNIK | Not applicable | Shared kiosk privacy precludes persisting a draft across visits |
| LAW-PEAK-END | Pass | Simulated lost response recovered the same reference |
| LAW-FITTS | Partial | Common form and navigation targets are 48px. Some inline links are smaller |
| LAW-DOHERTY | Not measured | Busy and progress states exist. No throttled latency benchmark |
| LAW-HICK | Pass | Two citizen links and one staff entry on home |
| LAW-CHOICE-OVERLOAD | Partial | Directory search narrows the roster. Native recipient lists have no dedicated search |
| LAW-PARETO | Pass | Submission, tracking and login all start directly on home |
| LAW-GOAL-GRADIENT | Pass | Current and completed steps have distinct markers |
| LAW-FLOW | Pass | Audio and fallback paths completed without extra onboarding |
| LAW-PARKINSON | Partial | Capture limits are visible. Total completion time depends on the message |
| LAW-JAKOB | Pass | Conventional labeled inputs, search, Escape and Back behavior |
| LAW-MENTAL-MODEL | Pass | Observed behavior matches the Uzbek action names in the tested paths |
| LAW-ACTIVE-USER | Pass | Recipient fallback and recording instructions appear in the relevant step |
| LAW-TESLER | Pass | Phone prefix and uncertainty option are prefilled |
| LAW-POSTEL | Pass | Spaced Uzbek number accepted and normalized |
| LAW-OCCAM | Pass | No new submission fields or steps |
| LAW-AESTHETIC-USABILITY | Pass | Workflow assertions and a focus regression test complement screenshots |
| LAW-COGNITIVE-BIAS | Pass | Consent begins unchecked and requires explicit action |

## Practical UI checklist

Grouped review of the shared screens at 1440px and 390px.

| ID | Answer and evidence |
| --- | --- |
| A1 | Yes. Step numbers show progress, chevrons indicate links, and the deadline signals urgency |
| A2 | Yes for entry. One activation before and after for each of submit, track and login. Consent and media review remain separate |
| A3 | Yes. The skyline is a decorative background outside the tab order |
| A4 | Yes. Navigation has text, current-page state and named icon controls |
| A5 | No. The generated scales are extended for the hero, illustration and chart dimensions |
| B1 | Yes for checked pairs. Text and control tokens passed the light palette checks |
| B2 | Yes. State words, error descriptions, arrows and checkmarks supplement color |
| B3 | No. Cobalt also identifies the brand, numbered steps and new appeals |
| B4 | No. Amber is also used in the illustration and guide, separate from live status labels |
| B5 | No. Illustration and chart series include dedicated accents |
| C1 | Yes. The primary home and role actions have the strongest button emphasis |
| C2 | Yes. 4, 8, 16, 24 and 32px spacing recur |
| C3 | Yes. The guide uses spacing and lists use row separators |
| C4 | Yes. Status chips have a dot and no press states |
| C5 | Yes. Shared page gutters align headings and content |
| C6 | Not fully tested. Seeded values fit and long names can wrap. Extreme counts were not seeded |
| D1 | No. Two weights and a system stack are shared. Display and compact labels extend the scale |
| D2 | Yes for long replies. 19px text, 1.6 line height, 72ch maximum |
| D3 | Yes. Short action names lead the public workflow |
| D4 | Yes. Stage headings describe entry, recording, confirmation and acceptance |
| D5 | Yes. Existing Uzbek terms and date formatting are retained |
| D6 | Yes. Queue links include references, status links have names |
| E1 | No for toolbars. Entry forms stack fields. Related filters align horizontally on wide screens |
| E2 | Yes. Intake retains the same fields and optional recipient |
| E3 | No. Native required flags are retained without adding visible asterisks to every label |
| E4 | No. Full width phone and name fields share one alignment |
| E5 | Partial. Instructions stay visible in normal layout. Software keyboard coverage not measured |
| E6 | Yes. Search, receipt and login fields have independent labels |
| E7 | No. Recording modes are exposed, recipient and role lists use native selects |
| E8 | Yes. Active account, public listing and consent checkboxes are positive |
| E9 | Yes for token borders. Native checkbox rendering varies by platform |
| E10 | Partial. Name, phone and date errors are local. Remote failures use a form alert |
| E11 | Yes. Three intake stages and separate staff editor dialogs |
| F1 | Yes for main tasks. A filled submit button appears in the active form |
| F2 | Yes. Fill, outline and text distinguish action weight |
| F3 | No. Some unavailable pagination and recording actions depend on contextual cues |
| F4 | Yes. Editor save precedes cancel and intake proceeds at the end of the form |
| F5 | No. Preserved short labels such as Saqlash and Izlash |
| F6 | No. Inline links are smaller than the preferred 48px target |
| F7 | Yes. Workflow changes require confirmation and password reset states the session consequence |
