# Issue tracker: Local Markdown

Issues and PRDs for this project live as Markdown files in `.scratch/`.

## Conventions

- One feature per directory: `.scratch/<feature-slug>/`
- The PRD is `.scratch/<feature-slug>/PRD.md`
- Implementation issues are `.scratch/<feature-slug>/issues/<NN>-<slug>.md`, numbered from `01`
- Triage state is recorded as a `Status:` line near the top of each issue file
- Comments and conversation history append under a `## Comments` heading

## Publishing

When a skill says to publish to the issue tracker, create a file under `.scratch/<feature-slug>/`, creating the directory if needed.

## Reading

When a skill says to fetch a ticket, read the referenced local Markdown file. The user will normally provide its path or issue number.
