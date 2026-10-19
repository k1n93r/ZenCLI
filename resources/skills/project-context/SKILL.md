---
name: project-context
description: Build an accurate mental model of an unfamiliar or large codebase before changing it - structure, entry points, conventions, how to build/test/run. Use at the start of work in a new repository or before a change that spans many files.
---

# Project context

Spend a few minutes understanding the project so changes fit it the first time.

## 1. Read the project's own instructions
Look for and read, in this order: `AGENTS.md`, `CLAUDE.md`, `.cursor/rules`, `CONTRIBUTING.md`, `README.md`, `docs/`. They override general habits.

## 2. Map the structure
- List the top-level folders and the main config files (package.json, pyproject.toml, go.mod, Cargo.toml, *.csproj, Makefile, docker-compose.yml...).
- Identify: language and framework versions, package manager, entry points (main, server, CLI, routes), where tests live, where configuration and secrets are loaded.
- Use search (grep/glob) to find where the feature you are about to touch lives, and who calls it. Read the callers too.

## 3. Learn the conventions
- Naming, file layout, error handling, logging, state management, styling approach, test style.
- Copy the patterns of neighbouring code instead of introducing new ones.

## 4. Know how to verify
- Find the commands to install, build, lint, test and run (scripts in package.json, Makefile targets, CI workflow files).
- Run the relevant test or build once before changing anything, so you know the starting state.

## 5. Keep notes for the session
Write a short summary for yourself (5-10 bullets): stack, entry points, where the relevant code is, build/test commands, conventions to follow. If the user asks to remember it for next time, save it into the project's `AGENTS.md`.

## 6. Then plan
For multi-file work, list the files you will change and why before editing. Prefer small, verifiable steps.
