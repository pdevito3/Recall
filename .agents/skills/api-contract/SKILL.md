---
name: api-contract
description: Regenerates and checks the Kubb API contract of the SPA. Use when you change an endpoint, a DTO, an endpoint name or tag, or an OpenAPI transformer, when the `api-contract` CI job fails, when a generated file has a merge conflict, or when a generated type in `frontend/src/api/generated*/` is wrong.
---

# API contract

## Procedure

1. From the repository root, build the Server: `dotnet build Recall.Server --no-incremental`. The build must end with 0 errors. It writes one document for each API version: `Recall.Server.json` for v1, and `Recall.Server_v<n>.json` for each later version.
   - Use the Debug configuration, the default. A build in another configuration writes nothing.
   - A build with nothing to compile does not write the document again. `--no-incremental` makes it write the document.
   - A failed build keeps the old document. Then step 2 gives the old contract and shows no error.
2. In `frontend/`, run `pnpm generate:api`.
3. Stage the contract: `git add Recall.Server/openapi frontend/src/api`. Run `pnpm generate:api` again. Then `git diff --exit-code -- Recall.Server/openapi 'frontend/src/api/generated*'` must show nothing. A diff here means that a generated file changed after step 2, or that two runs give different output.
4. In `frontend/`, run `pnpm build`, `pnpm lint`, `pnpm test`, and `pnpm test:e2e`. The `api-contract` job runs the first three, and the `functional` job runs `pnpm test:e2e`. `tsc` compiles the generated files, so a renamed or removed field fails at each caller.
5. Commit the Server change, the document, and the generated files in one commit.

## Fix the cause on the Server

- **A generated type is wrong.** Find the property in the document. Find the transformer or the attribute that sets it in `docs/frontend.md#a-generated-type-is-wrong`. Fix the DTO, the attribute, or the transformer. A transformer can read attributes with reflection. Use the `source-generators` skill for the RS0030 rule. Add a test in `OpenApiTransformerTests` (unit) or `OpenApiDocumentTests` (functional). Then do the procedure.
- **A generated file has a merge conflict.** Take either side of each generated file and of the document. Then do the procedure.
- **The `api-contract` job fails.** Do the procedure on your branch and commit the result. The job deletes the committed contract, builds the Server, runs `pnpm generate:api`, and fails on a diff.

## Use the generated contract in the SPA

The rules are in `docs/frontend/server-state.md` and `docs/frontend.md`.

- Pick `throwOnError` by the error mode that `docs/frontend.md#api-client` gives.
- If `stringWithMaxLengthOf`, `maxLengthOf`, `minimumOf`, or `maximumOf` throws because the contract has no limit, add `[SchemaMaxLength]`, `[SchemaMinimum]`, or `[SchemaMaximum]` to the request DTO on the Server and regenerate. See `docs/frontend.md#forms`.

## Review the result

Before you call the change done, make sure that each item is true:

- [ ] Step 3 shows no diff.
- [ ] Step 4 passes.
- [ ] The diff has no hand change under `frontend/src/api/generated*/` or `Recall.Server/openapi/`.
- [ ] The Server change, the document, and the generated files are in one commit.
