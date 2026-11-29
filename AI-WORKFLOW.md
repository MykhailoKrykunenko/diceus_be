# AI Workflow

How AI was used to build this assessment (back end: this repository; front end:
[diceus_fe](https://github.com/MykhailoKrykunenko/diceus_fe)), what it produced, where it was wrong, and how that was caught.

## 1. Tools

| Tool | Used for |
|---|---|
| **Claude** (Claude Code, in a Claude project) | Main development partner: reading the specs, schema design, code, tests, Bicep, GitHub Actions, documentation, Azure troubleshooting, final requirements review. It worked directly in the local repositories (`D:\sites\diceus`, `D:\sites\diceus-fe`) through Remote Control, so it could build, run tests, start the app and check it in a browser. |
| Visual Studio / VS Code | Reading and reviewing the generated code, running the app, Swagger. |
| Azure CLI, GitHub CLI | Running the generated setup script against my own subscription. |

Prompts were written in Ukrainian; the quotes below are given in the original with an English translation.

## 2. Process

The work was organised as one Claude project with a separate thread per stream, all sharing the specification
and project memory:

1. **Specs first.** A thread translated both documents (the functional specification and the assessment brief) into
   Ukrainian and produced a summary with **10 contradictions** between them (reserve component names, `SlaBreached`
   status vs "do not change the status", `PUT` vs insert-only reserves, `OrganisationId` vs `OrganizationEntityId`, …).
   I chose the rule "the detailed specification wins, every conflict is written down as a decision" — that list became
   section 4 of [ARCHITECTURE.md](ARCHITECTURE.md).
2. **Back end** in small, reviewable steps, one commit each: skeleton + database design → CQRS handlers, domain rules
   and GL job → documents, SLA job, `PUT` reserve → CI/CD and Azure. Each step was given the relevant spec sections
   verbatim, and each result was checked by me (code review, Swagger, LocalDB, Docker + Azurite) before the next one.
3. **Front end** the same way: stack decisions from me (signals instead of NgRx, Material, i18n), screens generated
   from spec section 11, then several rounds of review in the browser at 1280 px with screenshots of what was wrong,
   then code-quality work (linters, file structure, barrels).
4. **Deployment** to my own Azure Free Trial subscription: Claude wrote the Bicep template, setup script and
   workflows; I ran them and fed the real errors back.
5. **Review.** A final thread checked both repositories against every requirement of both documents and tested the
   live API and front end in a browser. It found that this file was missing and that README / ARCHITECTURE were
   out of date, which led to this update.

Rules I kept throughout: AI output is a draft until I have run it; spec text goes into the prompt rather than a
paraphrase; one concern per commit, so a wrong turn is cheap to revert; secrets never go into prompts or files
(user-secrets locally, Key Vault in Azure).

## 3. Characteristic prompts

**1. Start of the back end — scope and order.**
> «Окей починай новий проект на .net 9, спершу зробим бек-енд далі фронт. Перша задача це зараз зробити базовий
> проект, і спроектувати базу даних» + spec sections 1–15 pasted below.
>
> *"OK, start a new .NET 9 project: back end first, then front end. The first task is the base project and the
> database design."*

Purpose: force the data model to be designed before any application code (assessment 1.4), with the full text of the
spec in context, so conventions from section 15 (sequential GUIDs, `DECIMAL(19,4)`, soft delete, tenant, `ROWVERSION`)
were applied from the first migration instead of retrofitted.

**2. Start of the front end — architectural constraints up front.**
> «давай почнемо робити фронт, підніми чистий Angular проект, будем використовувати сервіси + сигнали, без ngRx, для
> стилізації будем використовувати Angular Material» + spec section 11 pasted below.
>
> *"Let's start the front end: a clean Angular project, services + signals, no NgRx, Angular Material for styling."*

Followed a few minutes later, before any UI text was written:
> «Поки ти ще не почав роботу з текстами, додай ще якусь i18n бібліотеку, нехай буде лише en але щоб всі тексти були в .json»
>
> *"Before you start on the texts, add an i18n library — English only, but every text in a .json file."*

Purpose: state management and i18n are expensive to change later, so they were decided by me and given as
constraints, not left to the model's defaults.

**3. Concrete UI defects plus a request to find the same class of problem everywhere.**
> «1) Іконки не по центру відносно тексту, немає відступу для кнопок 2) Текст склеєний з chips … запусти сам сайт і
> перевір весь флоу, всі сторінки, чи немає там таких чи схожих помилок, дивись на маленькому екрані 1280px»
>
> *"Icons are not centred with the text, buttons have no spacing, text is glued to the chips… Run the site and go
> through the whole flow, every page, looking for these or similar problems, at 1280 px."*

Purpose: instead of fixing three screenshots, make the model audit the whole UI against the spec's 1280 px
requirement. It found and fixed problems I had not reported: a horizontal scrollbar at exactly 1280 px, filters
wrapping to two lines, and an "No claims yet" empty state flashing before the first load.

**4. Code quality tooling.**
> «додай базові лінтери, те що рекомендується для angular, scss і т.д., додай husky для pre-commit хуків, налаштуй і
> прожени всі лінтери/прітер»
>
> *"Add the basic linters recommended for Angular, SCSS and so on, Husky for pre-commit hooks; configure them and run
> all linters / Prettier."*

Result: angular-eslint (recommended + template accessibility, `OnPush`, signals, new control flow), Stylelint,
Prettier with LF endings, Husky + lint-staged, `npm run check` in CI. Every later front-end commit went through the hook.

**5. Challenging the model's own structure.**
> «поясни мені чому ти все робив в TS файлах? там і стилі і логіка і html, хіба це best practice для ангуляру?»
>
> *"Explain why you put everything into the .ts files — styles, logic and HTML. Is that best practice for Angular?"*

Then: «пройдись по всьому проекту і пододавай правильні index.ts файли» (*"add proper index.ts files across the
project"*) and «для кожного компонента своя директорія» (*"a separate folder for every component"*). See mistake 1 below.

## 4. Generated by AI vs. designed or changed by me

| Area | AI | Me |
|---|---|---|
| Requirements | Translation, summary, list of contradictions between the two documents | The rule for resolving them; reviewing each decision in ARCHITECTURE.md section 4 |
| Architecture | Proposed layering, aggregates, ledger design for reserves, claim-number strategy | Five projects with a separate Persistence project (as the brief asks); signals without NgRx; Material; Transloco; the folder / barrel / per-component structure of the front end |
| Code | Most of the C# and TypeScript: entities, EF configurations, migrations, handlers, validators, jobs, controllers, Angular screens and stores | Review of every commit; running it locally (LocalDB, Docker + Azurite, browser); UI and UX corrections |
| Tests | 51 back-end tests (domain, persistence on real SQL Server, end-to-end API) and the front-end unit tests | Asking for the specific cases (concurrency of claim numbers, GL job run twice, self-approval) and checking they fail when the rule is broken |
| Infrastructure | Bicep, setup script, both workflows, least-privilege SQL user | Running them on my subscription, choosing F1 for the Free Trial, reporting every failure back with the full log |
| Documentation | Drafts of README, ARCHITECTURE.md, DEPLOY.md and this file | Content decisions, corrections, final review |

## 5. Where AI was wrong and how it was fixed

**1. Component templates and styles inlined in `.ts` files.** The first front-end version put templates and styles
of nine components (Overview, Parties, Documents and Audit tabs, both dialogs, party fields, policy search, confirm
dialog) into the `@Component` decorator — some of them 100–200 lines of HTML. When I asked whether that was best
practice, it agreed it was not: the Angular style guide and `ng generate` use separate files for anything beyond a few
lines, and inline templates lose editor support and make Stylelint need `postcss-angular` hacks. Fixed in
`7dd8e52` (separate `.html` / `.scss`; only the one-line status chip stays inline, which I agreed with), then
`3515479` (`index.ts` barrels, `@core` / `@shared` aliases, ESLint rule against deep imports) and `3d26b0f`
(one folder per component, moved with `git mv` to keep history).

**2. `git add -A` committed my local test key.** I had put a test JWT signing key into `appsettings.json` to run the
API. The model staged everything with `git add -A` and committed it together with its own change. I asked for a soft
reset; it ran `git reset --soft HEAD~1`, acknowledged the cause, and from then on staged only the files it had
changed. The real development key lives in `appsettings.Development.json` (local only) and production secrets in
Key Vault.

**3. Unreadable Swagger schema names.** For schema ids it used `Type.FullName`, so generic DTOs appeared in Swagger
with the full assembly-qualified name and version. I spotted it in Swagger; fixed in `6bb44d6`
(`PagedResultOfAuditEntryDto`), with a check that all 52 schema ids are unique.

**4. The Azure setup script leaked secrets and broke them.** The first version passed generated passwords on the
`az` command line. On Windows `az` goes through `cmd.exe`, which expanded `%…%` inside the passwords, so the
deployment failed — and the script's error message then printed the whole command line, passwords and licence key
included, to my console. Fixed in `b6cc646`: parameters go through a temporary parameters file, nothing secret is
printed. The SQL passwords and JWT key are generated again on every run of the script, so the ones that had been
printed were replaced on the next run.

**5. The script reported success after failing.** When I ran it with a wrong repository name, every `gh` call
returned 404, yet the script printed "Variables and secrets set". Fixed in `64cca38`: it now stops with an
explanation. `4dda28a` added `-PrintGitHubSettings` for the case where the person running it is a collaborator and
cannot write repository secrets.

**6. Infrastructure assumptions that did not hold for a Free Trial subscription.** The template defaulted to
West Europe and App Service B1. West Europe refused new customers, Sweden Central had no free B1 capacity, and
finally the subscription turned out to have a B1 quota of 0. The model kept proposing other regions; the actual fix
came from me — switch to the Free F1 tier. Fixed in `f50d44d` (default region, separate Static Web App region),
`5c36ace` (separate App Service region) and `de77312` (F1 by default, Always On and health check off because F1
does not support them, `-AppServiceSku B1` to go back). The trade-off (the app sleeps, so the SLA job only runs while
it is awake) is documented in README.

**7. OIDC subject format.** The deployment failed with `AADSTS700213: No matching federated identity record`.
The script registered only the classic subject `repo:owner/repo:…`, while GitHub sent the newer immutable-id format
`repo:owner@<id>/repo@<id>:…`. The model read the log correctly and fixed it in `518e65c` (both formats registered).

**8. UI defects it did not see itself.** The first front end passed its own browser check but had black menu text on
the navy toolbar, fields glued together in the FNOL form, an amount field label overflowing, icons off-centre and a
horizontal scrollbar at 1280 px. These needed my screenshots and two rounds (`6fd5727`, `69daa7f`). Generated UI
"works" long before it looks right; visual review stayed a human job.

**Where it was right and I was not:** after the `@core` / `@shared` aliases were added, VS Code showed
`'imports' must be an array of components…` on `LabelPipe`. I suspected a real bug; the model pointed out that the
AOT production build, ESLint and tests were all green, so it was the Angular Language Service still using the old
`tsconfig` — restarting the language server cleared it.

## 6. Honest assessment

Most valuable:

- **Volume with consistency** — EF Core configurations, DTOs, handlers, validators and Angular screens that follow
  one convention throughout; this would have taken most of the time budget by hand.
- **Reading the specification closely** — the contradiction list and the decision log (39 decisions) came from the
  model comparing the documents line by line, which I then reviewed.
- **Tests and infrastructure** — integration tests on a real SQL Server, Bicep and workflows with least-privilege
  SQL and OIDC are things I would otherwise have cut for time.
- **Diagnosing cloud errors** — given the full log, it identified the cause quickly (cmd.exe quoting, quota, OIDC
  subject format), though not always the right remedy (see mistake 6).

Least valuable / needed the most supervision:

- Visual quality of the UI and project-structure conventions: correct but not what a reviewer expects until pushed.
- Assumptions about the environment (subscription limits, how my chat client mangles commands when copied: links
  inserted into `Microsoft.Storage`, `$_` turned into `$`) — the model only learns these from real errors.
- Git hygiene: it must be told exactly what to stage.

## 7. AI conversation history

The full history is the Claude project with one thread per stream: requirements translation and analysis,
back end and database, front end, and the final requirements review. It is provided with the submission as an
export / share link (link: _to be added_).
