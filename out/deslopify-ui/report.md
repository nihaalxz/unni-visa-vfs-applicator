# Deslopify UI Report — `/applications/1`

**Target:** `http://localhost:5180/applications/1`  
**Audit summary:** 7 of 21 patterns found, 7 fixed.

## Patterns Found & Changes Made

1. **Pattern 2 — Borders around every block**
   - **Where:** `frontend/src/routes/applications/[id]/+page.svelte` (left column stacked 3 separate `bg-white border border-slate-200 rounded-xl` cards, nested `border-l-2` stripes on every Activity Log entry, and a double-bordered dark browser frame `bg-slate-900` > `border border-slate-700 rounded-lg bg-slate-950` inside the right card).
   - **What changed:** Unified the left column sections (`Passport & applicants`, `Contact & portal details`, `Activity log`) into a single `bg-white border border-slate-200 rounded-lg` panel separated by `divide-y divide-slate-200`. Replaced the `border-l-2` log lines with clean `divide-y divide-slate-100` spacing. Removed the extra outer dark bezel and inner `border-slate-700 rounded-lg` box around the remote browser canvas.

2. **Pattern 5 — Badges and dots that mean nothing**
   - **Where:** `frontend/src/routes/+layout.svelte` (`Human-Monitored Mode` green pill in the top navigation bar) and `frontend/src/routes/applications/[id]/+page.svelte` (`Bahrain eVisa` / `Saudi VFS` grey pill next to the stage status badge).
   - **What changed:** Removed the permanent decorative `Human-Monitored Mode` pill from the global header, and rendered the target portal (`Bahrain eVisa` / `Saudi VFS`) as plain metadata text beside the real stage status badge (`Live Browser Active`, `MRZ Verified`, `Verify Carefully`).

3. **Pattern 6 — Monospace labels and inputs**
   - **Where:** `frontend/src/routes/applications/[id]/+page.svelte` (`Passport No.` input used `font-mono`, and the remote browser URL bar used `font-mono`).
   - **What changed:** Switched both inputs to the main `IBM Plex Sans` font for visual consistency across the form.

4. **Pattern 8 — Long titles full of nouns / jargon subtitles**
   - **Where:** `frontend/src/routes/+layout.svelte` (`Bahrain eVisa & Saudi VFS Guided Workspace`), `frontend/src/routes/applications/[id]/+page.svelte` (`Passport OCR & Applicants` + `Uses isolated External Applicator OCR key`, `Live Interactive Portal Browser` + verbose instructional paragraph).
   - **What changed:** Shortened headings and removed internal implementation jargon (`Passport & applicants`, `Live portal browser`, concise 1-line instruction, `Bahrain eVisa & Saudi VFS workspace`).

5. **Pattern 11 — Overstuffed screens / competing primary actions**
   - **Where:** `frontend/src/routes/applications/[id]/+page.svelte` had two competing solid `bg-slate-900` primary buttons (`Upload Passport` and `Start Live Browser`) visible simultaneously, plus an oversized `1440 / 960` empty black canvas when the browser session was stopped.
   - **What changed:** Made `Start Live Browser` (or `Fill Visible Fields` when live) the single primary CTA once an applicant is present, demoting `Upload Passport` to a secondary outline button when applicants already exist. Kept `aspect-ratio` for active sessions (`frameSrc || wsConnected`) and used a compact `min-h-[360px]` idle container when stopped.

6. **Pattern 15 — Same radius and shadow on everything**
   - **Where:** `frontend/src/routes/+layout.svelte` and `frontend/src/routes/applications/[id]/+page.svelte` used `rounded-lg`/`rounded-xl` uniformly across panels, buttons, inputs, and alert banners.
   - **What changed:** Differentiated corner radii: `rounded-lg` on major container panels, `rounded-md` on form inputs, buttons, and alert banners, and `rounded-full` reserved strictly for real status badges.

7. **Pattern 16 — Light gray text on white**
   - **Where:** `frontend/src/routes/+layout.svelte` (`text-slate-500` on white for header subtitle and user role) and `frontend/src/routes/applications/[id]/+page.svelte` (`text-slate-500` on white for loading message and activity log metadata).
   - **What changed:** Upgraded secondary text on white to `text-slate-600` (`#475569`, ~7.5:1 contrast ratio) and idle dark-pane copy to `text-slate-200`/`text-slate-300` on `bg-slate-950`.

## Patterns Checked and Not Present (or Left Intentionally)

- **Pattern 1 (Colored stripe on rounded cards):** None on cards; log `border-l-2` lines were replaced with `divide-y`.
- **Patterns 3, 4, 7, 9, 10, 12, 13, 14, 17, 18, 19, 20, 21:** Not present (`lucide-svelte` icons used consistently; solid Tailwind slate/sky/emerald/amber tokens; no gradients, glassmorphism, glow, or fake proof).

## Files Changed

- `frontend/src/routes/+layout.svelte`
- `frontend/src/routes/applications/[id]/+page.svelte`

## What Only the User Can Provide

- None required for this screen (this is an authenticated internal operator workspace with no marketing testimonials, customer logos, or placeholder media).
