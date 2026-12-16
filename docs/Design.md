# Design notes

## The write path

1. The player selects a free time. The browser sends a JSON request with a CSRF token and session cookie.
2. ASP.NET Core checks authentication. The route calls `BookingService.Reserve`, which validates the time against the club clock and reads the price from the database.
3. The service starts a transaction, inserts or updates a booking and claims each required half hour. It queues a notice in the same transaction.
4. A successful commit returns the reservation reference. A conflicting slot key rolls back every change and the client receives HTTP 409. The worker sees only committed notices.

An availability result is a snapshot. It grants no hold. The UI refreshes an open schedule every 30 seconds and after a conflict.

## Why the key works

A 10:00–11:30 booking on Court 01 needs three keys for that date. The minutes are 600, 630 and 660. Another reservation starting at 11:00 also needs 660. Two different bookings cannot own that same primary key. An 11:30 start only needs minutes starting at 690, so it can follow the first booking immediately. This approach relies on every booking using the same 30-minute grid.

Rescheduling deletes the existing slots and adds the replacements inside a single transaction. If any replacement is already occupied, the old slots come back on rollback. Cancellation deletes only slot rows, keeping the booking and its payment history.

## Tables and relationships

| Entity | Role |
| --- | --- |
| Member | An Identity user. One member can own many bookings. |
| Court | One named playing area with sport, surface and hourly price. |
| Booking | References a member and a court. Carries the agreed amount, status fields and checkout reference. A maintenance block has a zero amount. |
| Slot | References one booking. The primary key combines CourtId, Date and Minute. |
| Notice | A saved email snapshot with retry count, next attempt and delivery timestamp. |

Calendar times are stored as a club date and minutes after midnight. Oslo clock transitions occur outside opening hours. The calendar download converts the start and end to UTC. Operational timestamps such as creation and cancellation are stored in UTC.

## API at a glance

Run the app and open the [OpenAPI JSON](http://localhost:5180/openapi/v1.json). For browser calls use the same origin. Read `GET /api/session` to obtain the request token. Include it as `X-CSRF` on writes and obtain a fresh token after a login or logout. Keep the cookies between calls.

| HTTP request | Purpose |
| --- | --- |
| GET /health | Check database connectivity |
| GET /api/session | User, CSRF token, club clock and enabled features |
| POST /api/account/register | Supply name, email and password |
| POST /api/account/login | Supply email and password |
| POST /api/account/logout | End the session |
| GET /api/courts | All courts and rates |
| GET /api/availability | Query date, sport, duration and optionally a booking ID in moving |
| GET /api/suggestions | Query sport, duration, period and optional budget |
| GET or POST /api/bookings | List personal reservations or make one |
| GET, PUT or DELETE /api/bookings/{id} | Read, move or cancel |
| GET /api/bookings/{id}/calendar | Download an iCalendar event |
| GET /api/admin/day | Read the club report for a date |
| POST /api/admin/blocks | Close an available court for one session |
| POST /api/admin/settle/{id} | Record an external desk payment or completed refund |
| POST /api/bookings/{id}/checkout | Create or resume a hosted test session |
| POST /api/bookings/{id}/checkout/sync | Check a hosted session with Stripe |
| POST /api/bookings/{id}/checkout/close | Expire a pending session and return to desk payment |

For instance, run this in the developer console of the local Rally page. It reads options without creating a reservation.

```js
const query = new URLSearchParams({
  sport: "Tennis", duration: "90", period: "Afternoon", budget: "360"
});
console.table(await (await fetch("/api/suggestions?" + query)).json());
```

The schedule uses the start of the session to decide its period. Morning ends at noon. Afternoon ends at 17:00. The dashboard computes court use as booked minutes divided by total minutes available after maintenance. It counts active reservations for the chosen day, including completed sessions. Collected totals exclude cancelled bookings. The sport filter narrows only the rows beneath the daily totals.

## Trade-offs to discuss

- SQLite serializes writes. It works well for a local, single-instance club. For a busier multi-instance deployment, evaluate PostgreSQL, revisit database-specific conflict handling and rerun the same concurrency tests.
- A fixed time grid keeps the database constraint short. Arbitrary-minute sessions would call for a different overlap strategy.
- The outbox retries up to eight times with increasing delays. A crash after sending but before saving the delivery timestamp can repeat a message. Multiple workers would require a claiming strategy.
- Checkout reconciliation polls the provider every 30 seconds. Desk staff record refunds only after completing them separately. For real payments, add verified webhooks, payment reconciliation and automated refund processing.
