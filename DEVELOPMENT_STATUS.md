# Development Status

## Phase 1

- [x] Workspace inspected
- [x] .NET 10 solution created
- [x] Layered projects created and referenced
- [ ] PostgreSQL server connectivity verified locally
- [ ] Database migration applied
- [x] Homepage build/run verified

Database credentials must be supplied through User Secrets or environment variables.

## Phase 2

- [x] Database-backed catalogue service
- [x] Branch, semester, and subject pages
- [x] Notes search with filters and sorting
- [x] Pagination
- [x] Public route smoke rendering completed
- [ ] PostgreSQL migration and live catalogue data validation

## Phase 3

- [x] ASP.NET Core Identity with administrator roles
- [x] Secure login cookie and account lockout
- [x] Login fixed-window rate limiting
- [x] Logout and administrator password change
- [x] Protected dashboard route
- [x] Audit log persistence
- [x] Security headers and CSRF protection
- [ ] PostgreSQL migration and live authentication validation

## Phase 4

- [x] Private PDF storage service
- [x] PDF signature and size validation
- [x] SHA-256 duplicate detection
- [x] Administrator single and bulk upload surfaces
- [x] Public anonymous submission and status lookup
- [x] Quarantine storage for submissions
- [x] Pending approval and rejection workflow
- [ ] PostgreSQL migration and live upload validation

## Phase 5

- [x] Published-only note detail access
- [x] Note detail metadata and related notes
- [x] Database-backed library filtering and sorting
- [x] Pagination
- [x] Anonymous reading-session tracking foundation
- [x] View-count increment
- [ ] PostgreSQL migration and live search/detail validation

## Phase 6

- [x] PDF.js 6.5.438 assets vendored locally
- [x] Custom reader toolbar and thumbnails
- [x] Free anonymous PDF reader route
- [x] Dynamic watermarks
- [x] Short-lived private file tokens
- [x] Copy, print, right-click, and drag deterrents
- [x] Responsive reader layout
- [ ] Live PostgreSQL/private-PDF reader validation

## Phase 7

- [x] Razorpay test-mode order creation
- [x] Server-side checkout signature verification
- [x] Webhook signature verification
- [x] Idempotent payment event records
- [x] Individual and package purchase entities
- [x] Download entitlements
- [x] Package entitlements

## Phase 8

- [x] Database-backed advertisement settings
- [x] Admin placement management
- [x] `/ads.txt` endpoint
- [x] No fake AdSense identifiers

## Phase 9

- [x] Visitor and reading-session dashboard metrics
- [x] Purchase and revenue reports
- [x] Individual/package revenue separation
- [x] Download and audit logging
- [x] Security headers and anti-forgery

## Phase 10

- [x] Local PostgreSQL database created
- [x] EF Core migrations applied
- [x] README and status documentation updated
- [ ] Production secret configuration
- [ ] External Razorpay test credentials
- [ ] External AdSense configuration

## Deployment status

- [x] Local PostgreSQL database created
- [x] All migrations applied
- [x] Local application launched
- [x] Public GET smoke routes verified
- [x] Development admin setup route available
- [ ] Production administrator account created
- [ ] Razorpay live/test credentials configured
- [ ] AdSense publisher details configured

## Admin notes review and visitor records

- [x] Admin notes list with pending/verified/published filters
- [x] Private PDF preview for administrators
- [x] Verify-only, verify-and-publish, publish, and unpublish actions
- [x] Admin single and bulk uploads enter verification queue
- [x] Public submission approval verifies before publishing
- [x] Visitor page views recorded with hashed random cookie ID
- [x] Admin-only visitor records page with unique visitor and visit counts
- [x] No visitor IP address or name collection
- [x] Visitor tracking migration applied locally
- [ ] Initial administrator account creation by site owner
