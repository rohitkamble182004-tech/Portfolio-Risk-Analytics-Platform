# Portfolio Risk Analytics Platform

Production-grade Portfolio Risk Analytics Platform built using:

- FastAPI
- Next.js
- Docker
- PostgreSQL
- Redis
- Monte Carlo Simulation
- VaR / CVaR Analytics
- Stress Testing
## Frontend API base URL

Set `NEXT_PUBLIC_API_BASE_URL` to the API **origin only** (no `/api/v1`).
The frontend appends `/api/v1` once in `frontend/services/apiClient.ts`, so
service paths stay relative (e.g. `/portfolios`).

Example (local): `NEXT_PUBLIC_API_BASE_URL=http://127.0.0.1:5280`
