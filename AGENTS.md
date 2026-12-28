# XML Print Bridge

- Keep code, customer data, fonts, logos, templates and production configuration of the applications that use the bridge out of this repository.
- Use synthetic data and capture mode for integration tests. Never print to a real queue as a side effect of tests.
- Version this repository independently from its consumers. Record unreleased changes in CHANGELOG.md and cut numbered releases deliberately.
- Run npm ci --offline --ignore-scripts --no-audit --no-fund and npm test before handing off changes.
- Keep the documentation true to the code. `test/docs.test.mjs` checks settings, error codes and links.
- To integrate the bridge in another application, follow `docs/integrate-with-ai.md` instead of this file.
