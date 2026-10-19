---
name: frontend-design
description: Design and build distinctive, production-quality user interfaces (web pages, landing pages, dashboards, components, apps). Use whenever the task involves UI, layout, styling, CSS, Tailwind, React/Vue/Svelte views or anything the user will look at.
---

# Frontend design

Goal: interfaces that look intentionally designed, not like a generic template, and that work on every screen size.

## 1. Decide the direction before writing code
Write 3-5 lines answering:
- Who uses this and what is the one thing they must do or understand on this screen?
- Tone: pick one clear direction (editorial, technical/dense, playful, premium/minimal, brutalist, retro...). Commit to it.
- Palette: 1 dominant neutral family, 1 accent, semantic colors (success/warning/danger). Write them as CSS variables / design tokens.
- Type: one display face and one text face (or one variable family), a type scale (e.g. 12/14/16/20/28/40), line-height 1.4-1.6 for body.
- Vietnamese (or any non-Latin-1) content: only pick web fonts that ship that subset (Google Fonts: Be Vietnam Pro, Inter, Lexend, Playfair Display, Lora, Montserrat, Nunito, Roboto...), add `&subset=vietnamese` where supported, and use a system fallback stack that also covers it (`"Segoe UI", Roboto, Arial, sans-serif`). Check that stacked diacritics (ấ, ợ, ữ) render correctly.
- Spacing scale (4/8/12/16/24/32/48/64) and one border radius.

Follow the project's existing design system, component library and tokens if it has one. Only invent a direction for new projects.

## 2. Layout
- Design mobile first. Check 360px, 768px and 1280px widths. No horizontal scrolling at 360px.
- Use CSS grid/flex with gap; avoid magic margins and fixed heights for text containers.
- Clear hierarchy: one primary action per view, obvious headings, generous whitespace around important content.
- Align to a grid. Consistent gutters. Max line length ~70 characters for reading text.

## 3. Details that make it look designed
- Real content, not "Lorem ipsum": realistic names, numbers, dates.
- States for every interactive element: hover, focus-visible (visible ring), active, disabled, loading, empty, error.
- Subtle depth: borders and soft shadows used consistently, not on everything.
- Motion: 150-250ms ease-out transitions for state changes; respect `prefers-reduced-motion`.
- Icons from one set, one stroke width.
- Dark mode via tokens when the project supports it, with readable contrast in both themes.

## 4. Accessibility (not optional)
- Text contrast >= 4.5:1 (3:1 for large text and UI borders).
- Semantic HTML: button for actions, a for navigation, label for inputs, landmarks (header/main/nav/footer), one h1.
- Keyboard: everything reachable with Tab, logical order, Escape closes dialogs, no focus traps.
- Images have alt text; icon-only buttons have aria-label.

## 5. Verify visually
- Run the dev server or open the HTML file and look at the result. If a browser or screenshot tool is available, take screenshots at mobile and desktop widths and fix what looks off: overflow, cramped spacing, misaligned edges, low contrast, jumpy layout.
- Check the console for errors.
- Report what you checked and at which widths.
