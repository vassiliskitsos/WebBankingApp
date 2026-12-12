# Βάση δεδομένων & Seed Data

Το σχήμα της βάσης δεδομένων διαχειρίζεται αποκλειστικά μέσω **EF Core Migrations** (`WebBanking.Api/Data/Migrations/`). Δεν χρησιμοποιούνται χειροκίνητα SQL DDL/DML scripts.

## Αυτόματη αρχικοποίηση (Development)

Κατά την εκκίνηση του `WebBanking.Api` σε περιβάλλον `Development`, η κλάση `DbInitializer` (`WebBanking.Api/Data/DbInitializer.cs`):

1. Εφαρμόζει τυχόν εκκρεμή migrations (`Database.MigrateAsync()`).
2. Εισάγει αρχικά δεδομένα επίδειξης μέσα σε μία ατομική συναλλαγή (idempotent — εκτελείται μόνο όταν ο πίνακας `Users` είναι κενός).

Για εκκίνηση χωρίς βάση δεδομένων ή σε integration/E2E test hosts που διαχειρίζονται μόνα τους τα migrations, απενεργοποιήστε την αυτόματη αρχικοποίηση θέτοντας:

```json
"Database": {
  "AutoMigrate": false
}
```

(ή μέσω environment variable `Database__AutoMigrate=false`).

## Αρχικοί λογαριασμοί επίδειξης (Seed)

> **Σημείωση:** Τα αρχικά υπόλοιπα των λογαριασμών είναι σταθερές τιμές εκκίνησης για επίδειξη· οι ενδεικτικές συναλλαγές του ιστορικού δεν μεταβάλλουν αναδρομικά τα αναγραφόμενα υπόλοιπα.

| Username | Password | Ρόλος | IBAN | Αρχικό Υπόλοιπο |
|---|---|---|---|---|
| `admin` | `Admin123!` | `Admin` | — | — |
| `customer1` | `Customer123!` | `Customer` | `GR1601101250000000012300695` | `2500.00 EUR` |
| `customer1` | `Customer123!` | `Customer` | `GR4801401010101002100001234` | `5000.00 EUR` |
| `customer2` | `Customer123!` | `Customer` | `GR9608100010000001234567890` | `1200.00 EUR` |
