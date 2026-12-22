# XML Print Bridge

- Keep ABC ERP code, customer data, fonts and logos, proprietary template files, and production configuration out of this repository.
- Use synthetic data and capture mode for integration tests. Never print to a real queue as a side effect of tests.
- Version this repository independently from ERP consumers. Record unreleased changes in CHANGELOG.md and cut numbered releases deliberately.
- Run npm ci --offline --ignore-scripts --no-audit --no-fund and npm test before handing off changes.
