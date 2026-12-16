# rally-booking-system

Rally is a court booking app for a fictional club in Oslo. It's built with C# and ASP.NET Core. Players can book tennis, padel and squash courts. The staff view shows the day's bookings and lets the front desk record payments or close a court for maintenance.

If you're flexible about when to play, Find a time searches the next seven days. Pick a sport, a session length and a budget. For each available start time, Rally shows the cheapest court that fits.
Running locally
With the .NET 10 SDK installed, run the app from the folder containing Rally.sln.
dotnet run --project src/Rally
Or use Docker Compose.
docker compose up --build
Open localhost:5180. Rally creates a SQLite database with sample bookings on the first run. Docker keeps its own copy of the database.

Under Sign in, choose Player demo to book a court or Admin demo to manage the schedule. Keep the demo local since anyone who can reach it can sign in as an admin.
Booking conflicts
A 90-minute booking at 10:00 takes three half-hour slots starting at 10:00, 10:30 and 11:00. The next player can book from 11:30.

Each slot has a [primary key](src/Rally/Data/ClubDb.cs) made up of the court, date and start minute. That keeps two players from booking the same slot even if both saw it as available.

When a player [moves a booking](src/Rally/Features/BookingService.cs), Rally releases the old slots and reserves the new ones in a single transaction. If someone else got there first, the player keeps the original booking.
Tests
dotnet test Rally.sln
One of the [API tests](tests/Rally.Tests/ApiTests.cs) sends 20 requests for the same court and time at once. It expects one 201 Created and 19 409 Conflict responses.
