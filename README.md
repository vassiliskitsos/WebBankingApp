# WebBankingApp

Web εφαρμογή internet banking. Οι πελάτες βλέπουν τους λογαριασμούς τους, μεταφέρουν χρήματα, διαχειρίζονται δικαιούχους και βλέπουν το ιστορικό συναλλαγών. Οι διαχειριστές διαχειρίζονται χρήστες και λογαριασμούς.

Αυτό το αρχείο είναι η μοναδική τεκμηρίωση του έργου: απαιτήσεις, αρχιτεκτονική, API, οδηγίες εκτέλεσης και κανόνες συνεργασίας.

---

## 1. Τεχνολογίες

| Επίπεδο | Τεχνολογία | Ρόλος |
|---|---|---|
| Frontend | **Blazor WebAssembly** (C#) | SPA που τρέχει στον browser |
| Backend | **ASP.NET Core Web API** (C#) | REST API, επιχειρησιακή λογική, έλεγχος ταυτότητας |
| Πρόσβαση στα δεδομένα | **EF Core** (ORM) + **Repository pattern** | Η μόνη πρόσβαση στη βάση |
| Βάση δεδομένων | **PostgreSQL 16** | Σχεσιακή αποθήκευση |
| Εκτέλεση τοπικά | Docker Compose | Εκκίνηση της βάσης |
| Tests | xUnit + `WebApplicationFactory`, Playwright | Integration και end-to-end tests |

Κανόνες που ισχύουν σε όλη την εφαρμογή:

- **Dependency Injection** παντού. Τα services και τα repositories εγγράφονται στο `Program.cs`. Ποτέ `new` για service μέσα σε controller.
- **Result pattern**: οι επιχειρησιακές αποτυχίες επιστρέφονται ως `Result<T>`, δεν πετάγονται ως exceptions.
- **Repository pattern**: τα services εξαρτώνται από interfaces repository, όχι από το `DbContext`.
- **ORM μόνο**: καμία χειροκίνητη SQL. Το schema αλλάζει μόνο με EF Core migrations.
- Το frontend μιλά με το backend **μόνο** μέσω RESTful web services με JSON.

---

## 2. Απαιτήσεις (User Stories)

Μορφή: _Ως [ρόλος] θέλω [λειτουργία] ώστε [όφελος]._ Κάθε story χωράει σε ένα sprint.

| ID | Ως | Θέλω | Κριτήρια αποδοχής | Προτ. | Sprint | Story points |
|---|---|---|---|---|---|---|
| US-01 | Επισκέπτης | να δημιουργώ λογαριασμό | Μοναδικό username, κωδικός μόνο ως hash | Υψηλή | 1 | 3 |
| US-02 | Χρήστης | να συνδέομαι με username και password | Επιστρέφεται JWT, λάθος στοιχεία → μήνυμα σφάλματος | Υψηλή | 1 | 3 |
| US-03 | Πελάτης | να βλέπω τους λογαριασμούς και τα υπόλοιπά μου | Μόνο δικοί μου λογαριασμοί | Υψηλή | 2 | 3 |
| US-04 | Πελάτης | να μεταφέρω χρήματα σε άλλο λογαριασμό | Έλεγχος επαρκούς υπολοίπου, ατομική ενημέρωση | Υψηλή | 2 | 5 |
| US-05 | Πελάτης | να βλέπω το ιστορικό συναλλαγών | Ημερομηνία, ποσό, αντισυμβαλλόμενος, σελιδοποίηση | Μεσαία | 3 | 3 |
| US-06 | Πελάτης | να διαχειρίζομαι δικαιούχους (CRUD) | Προσθήκη, επεξεργασία, διαγραφή μόνο των δικών μου | Μεσαία | 3 | 3 |
| US-07 | Διαχειριστής | να βλέπω και να διαχειρίζομαι χρήστες και λογαριασμούς | Πρόσβαση μόνο με ρόλο `Admin` (RBAC) | Μεσαία | 4 | 5 |
| US-08 | Πελάτης | να αποσυνδέομαι | Το token διαγράφεται από τον client | Χαμηλή | 1 | 1 |

Κατάσταση κάθε story στο board: `Backlog` → `Sprint` → `Σε εξέλιξη` → `Έλεγχος` → `Ολοκληρώθηκε`.

- **Product backlog:** ο πίνακας παραπάνω.
- **Board (εργαλείο παρακολούθησης sprints):** [σύνδεσμος board](ΣΥΝΔΕΣΜΟΣ_BOARD) (Trello, Jira ή Azure DevOps). Ένα sprint = μία ομάδα stories στο board.

---

## 3. Αρχιτεκτονική

### 3.1 Γράφημα συστήματος

```mermaid
flowchart LR
    U["Χρήστης<br/>(browser)"] -->|HTTPS| FE["Frontend<br/>Blazor WebAssembly"]
    FE -->|"REST / JSON<br/>+ JWT"| BE["Backend<br/>ASP.NET Core Web API"]
    BE -->|"EF Core"| DB[("PostgreSQL 16")]
```

Το backend έχει 3 layers: **Controllers → Services → Repositories**. Τα services εξαρτώνται από τα interfaces των repositories, και η υλοποίηση με EF Core εγχέεται μέσω DI.

### 3.2 Στρώματα του backend

| Στρώμα | Φάκελος | Επιτρέπεται | Δεν επιτρέπεται |
|---|---|---|---|
| Controllers | `Controllers/` | Λήψη request, κλήση service, μετατροπή `Result` σε HTTP status | Επιχειρησιακοί κανόνες, πρόσβαση στο `DbContext` |
| Services | `Services/` | Κανόνες (υπόλοιπο, ownership), συντονισμός transactions, επιστροφή `Result<T>` | Γνώση HTTP, `IActionResult`, EF Core |
| Repository interfaces | `Services/Interfaces/` | Ορισμός συμβολαίου πρόσβασης σε δεδομένα | Υλοποιήσεις |
| Data | `Data/` | `AppDbContext`, entities, υλοποιήσεις repositories, migrations | Κανόνες εφαρμογής |

### 3.3 Result pattern

Τα services δεν πετούν exceptions για αναμενόμενες αποτυχίες (λάθος κωδικός, ανεπαρκές υπόλοιπο, μη υπαρκτός λογαριασμός). Επιστρέφουν `Result<T>`. Τα exceptions κρατιούνται για σφάλματα προγραμματισμού.

```csharp
public sealed record Error(ErrorType Type, string Message);

public enum ErrorType { Validation, Unauthorized, NotFound, Conflict, Unprocessable }

public readonly record struct Result<T>(T? Value, Error? Error)
{
    public bool IsSuccess => Error is null;
    public static Result<T> Ok(T value) => new(value, null);
    public static Result<T> Fail(Error error) => new(default, error);
}
```

Ο παρακάτω πίνακας αντιστοιχίζει κάθε `ErrorType` (από το `WebBanking.Contracts.Common`) στον αντίστοιχο κωδικό HTTP status που επιστρέφει ο controller:

| `ErrorType` | HTTP status |
|---|---|
| (επιτυχία) | `200 OK` ή `201 Created` |
| `Validation` | `400 Bad Request` |
| `Unauthorized` | `401 Unauthorized` |
| `NotFound` | `404 Not Found` |
| `Conflict` | `409 Conflict` |
| `Unprocessable` (π.χ. ανεπαρκές υπόλοιπο) | `422 Unprocessable Entity` |

Το `Error` είναι το εσωτερικό συμβόλαιο του `Result<T>`. Στις HTTP αποκρίσεις, οι controllers επιστρέφουν ενιαίο JSON σώμα `{ "message": "..." }`· ο τύπος σφάλματος εκφράζεται από το HTTP status και δεν επαναλαμβάνεται ως πεδίο `type`.

Ο ίδιος τύπος `Result<T>` χρησιμοποιείται και στο frontend. Το `ApiClient` επιστρέφει `Result<T>`, οπότε η UI χειρίζεται τα σφάλματα με τον ίδιο τρόπο.

### 3.4 Repository pattern

```csharp
// Services/Interfaces/IAccountRepository.cs
public interface IAccountRepository
{
    Task<Account?> GetOwnedAsync(int accountId, int userId, CancellationToken ct);
    Task<Account?> GetForUpdateAsync(int accountId, CancellationToken ct); // SELECT ... FOR UPDATE
    void Update(Account account);
}

// Services/Interfaces/IUnitOfWork.cs
public interface IUnitOfWork
{
    Task BeginAsync(CancellationToken ct);
    Task CommitAsync(CancellationToken ct);
    Task RollbackAsync(CancellationToken ct);
}
```

- Οι repositories επιστρέφουν entities. Δεν επιστρέφουν `IQueryable`, ώστε η λογική να μην διαρρέει στο query.
- Τα repositories δεν έχουν επιχειρησιακούς κανόνες. Ο έλεγχος υπολοίπου είναι στο service.
- Τα repositories δεν κάνουν `SaveChanges` μόνα τους. Η αποθήκευση γίνεται μέσω του `IUnitOfWork`, ώστε πολλαπλές αλλαγές να μπαίνουν στο ίδιο transaction.
- Το `UnitOfWork` (`Data/UnitOfWork.cs`) μοιράζεται το ίδιο scoped `AppDbContext` με τα repositories. Το `BeginAsync` ανοίγει transaction στη βάση, το `CommitAsync` κάνει `SaveChanges` και commit, και το `RollbackAsync` ακυρώνει το transaction και καθαρίζει τις αλλαγές που δεν αποθηκεύτηκαν. Το `RollbackAsync` μπορεί να κληθεί και δεύτερη φορά χωρίς σφάλμα.

### 3.5 Ροή μεταφοράς χρημάτων (US-04)

Η μεταφορά είναι **ατομική**: χρεώνεται η πηγή και πιστώνεται ο προορισμός, ή δεν αλλάζει τίποτα. Δύο ταυτόχρονες μεταφορές από τον ίδιο λογαριασμό δεν περνούν και τις δύο χωρίς έλεγχο υπολοίπου.

```mermaid
sequenceDiagram
    participant FE as Blazor client
    participant C as TransfersController
    participant S as TransferService
    participant R as IAccountRepository
    participant UoW as IUnitOfWork

    FE->>C: POST /api/transfers
    C->>S: TransferAsync(userId, request)
    S->>R: GetOwnedAsync(fromId, userId)
    alt Δεν υπάρχει ή ανήκει σε άλλον
        S-->>C: Result.Fail(NotFound)
        C-->>FE: 404
    else Ανήκει στον χρήστη
        S->>UoW: BeginAsync
        S->>R: GetForUpdateAsync (με σειρά Id)
        alt Ανεπαρκές υπόλοιπο
            S->>UoW: RollbackAsync
            S-->>C: Result.Fail(Unprocessable)
            C-->>FE: 422
        else Επαρκές υπόλοιπο
            S->>R: Update (χρέωση πηγής, πίστωση προορισμού)
            S->>UoW: CommitAsync (+ εγγραφή Transaction)
            S-->>C: Result.Ok(receipt)
            C-->>FE: 201 Created
        end
    end
```

- Τα δύο κλειδώματα γίνονται πάντα με αύξουσα σειρά `Id`. Έτσι αποφεύγονται τα deadlocks.
- Το κλείδωμα είναι `SELECT ... FOR UPDATE` μέσα στη συναλλαγή. Το υπόλοιπο ελέγχεται ξανά αφού κλειδώσει η γραμμή, γιατί ο έλεγχος πριν τη συναλλαγή μπορεί να είναι ήδη παλιός. Έτσι δεν γίνεται double-spend.
- Οι `TransferConcurrencyTests` (KAN-36) τρέχουν ταυτόχρονες μεταφορές σε πραγματική PostgreSQL (Testcontainers): 10 μεταφορές των 30 από υπόλοιπο 100 περνούν ακριβώς 3, αντίθετες μεταφορές A→B και B→A δεν κάνουν deadlock, πιστώσεις στον ίδιο λογαριασμό δεν χάνονται, και η μεταφορά περιμένει το κλείδωμα και βλέπει το νέο υπόλοιπο.
- Οι `TransfersApiTests` και `TransfersApiRollbackAndConcurrencyTests` (KAN-38) καλούν το `POST /api/transfers` μέσω `WebApplicationFactory` σε πραγματική PostgreSQL (Testcontainers), χωρίς mocks: `201`, `401`, `403`, `400`, `404`, `422`, rollback και ταυτόχρονα HTTP requests χωρίς double-spend. Για το rollback, ένα trigger που υπάρχει μόνο στη βάση του test απορρίπτει την εγγραφή στο `Transactions` μέσα στη συναλλαγή. Το API επιστρέφει `500` και τα δύο υπόλοιπα μένουν ίδια.
- Ο λογαριασμός που δεν ανήκει στον χρήστη επιστρέφει `404`, όχι `403`. Δεν αποκαλύπτουμε ότι υπάρχει.
- Το ποσό είναι `decimal(18,2)` στη βάση και `decimal` στον κώδικα. Ποτέ `float` ή `double` για χρήματα.
- Το ποσό πρέπει να είναι θετικό και ο προορισμός διαφορετικός από την πηγή. Ο έλεγχος γίνεται στο service.

### 3.6 Έλεγχος ταυτότητας και δικαιωμάτων

- **Login:** username και password. Ο κωδικός ελέγχεται με `PasswordHasher` (ASP.NET Core Identity). Αποθηκεύεται μόνο το hash.
- **JWT:** εκδίδεται με `Issuer` και `Expires` από το `.env` (`JWT_ISSUER`, `JWT_EXPIRES_MINUTES`). Το `JWT_SECRET` δεν μπαίνει ποτέ στο repo.
- **RBAC:** ρόλοι `Customer` και `Admin`. Τα endpoints `/api/admin/*` έχουν `[Authorize(Roles = "Admin")]`.
- **Ownership:** το `userId` παίρνεται από τα claims του JWT, όχι από το body του request.
- **Frontend:** το `AuthenticationStateProvider` και η απόκρυψη μενού ανά ρόλο είναι μόνο για την εμφάνιση. Η προστασία είναι στο backend.
- **Logout (US-08):** το token διαγράφεται από το `sessionStorage` μέσω JS interop και ο χρήστης μεταφέρεται στη σύνδεση (`/login`). Το Bearer header δεν στέλνεται πλέον. Περιορισμοί: το JWT είναι stateless, άρα ένα token που έχει ήδη αντιγραφεί παραμένει έγκυρο μέχρι τη λήξη του. Το logout δεν επηρεάζει άλλα tabs, γιατί το `sessionStorage` είναι ανά tab.

---

## 4. Μοντέλο δεδομένων

```mermaid
erDiagram
    USER ||--o{ ACCOUNT : "κατέχει"
    USER ||--o{ BENEFICIARY : "διαχειρίζεται"
    ACCOUNT ||--o{ TRANSACTION : "πηγή (FromAccountId)"
    ACCOUNT ||--o{ TRANSACTION : "προορισμός (ToAccountId)"

    USER {
        int Id PK
        string Username UK
        string PasswordHash
        string Role "Customer | Admin"
    }
    ACCOUNT {
        int Id PK
        int UserId FK
        string Iban UK
        decimal Balance "decimal(18,2)"
        string Currency "ISO 4217, π.χ. EUR"
        uint RowVersion "optimistic concurrency (PostgreSQL xmin)"
    }
    TRANSACTION {
        int Id PK
        int FromAccountId FK
        int ToAccountId FK
        decimal Amount "decimal(18,2), > 0"
        datetime CreatedAt "UTC"
        string Description
    }
    BENEFICIARY {
        int Id PK
        int UserId FK
        string Name
        string Iban
    }
```

- Το `Balance` ενημερώνεται στο ίδιο transaction με την εγγραφή της `TRANSACTION`. Οι `TRANSACTION` είναι το ιστορικό (ledger) και δεν τροποποιούνται ούτε διαγράφονται.
- Το `RowVersion` είναι ο έλεγχος ταυτόχρονων ενημερώσεων, μαζί με το κλείδωμα της ενότητας 3.5.
- Ο πίνακας `Transactions` έχει δύο check constraints: `CK_Transactions_Amount_Positive` (`Amount > 0`) και `CK_Transactions_DifferentAccounts` (`FromAccountId <> ToAccountId`). Τα foreign keys προς `Accounts` είναι `Restrict`, άρα λογαριασμός με κινήσεις δεν διαγράφεται. Το `CreatedAt` είναι `timestamp with time zone` και γράφεται μόνο σε UTC. Το `Description` έχει όριο 200 χαρακτήρων, όπως το `TransferRequest`.
- Η λίστα ιστορικού (US-05) είναι σελιδοποιημένη (`?page=&pageSize=`), ταξινομημένη ανά `CreatedAt` φθίνουσα.

---

## 5. API

Βάση διαδρομής: `/api`. JSON. `Authorization: Bearer <JWT>` σε όλα εκτός από τα `/api/auth/*`.

| Μέθοδος | Διαδρομή | Ρόλος | Περιγραφή | Story |
|---|---|---|---|---|
| POST | `/api/auth/register` | Ανώνυμος | Εγγραφή (`Customer`) | US-01 |
| POST | `/api/auth/login` | Ανώνυμος | Σύνδεση, επιστρέφει JWT | US-02 |
| GET | `/api/accounts` | Customer | Λογαριασμοί και υπόλοιπα | US-03 |
| POST | `/api/transfers` | Customer | Μεταφορά χρημάτων | US-04 |
| GET | `/api/transactions?page=&pageSize=` | Customer | Ιστορικό, σελιδοποιημένο | US-05 |
| GET | `/api/beneficiaries` | Customer | Λίστα δικαιούχων | US-06 |
| POST | `/api/beneficiaries` | Customer | Προσθήκη δικαιούχου | US-06 |
| PUT | `/api/beneficiaries/{id}` | Customer | Επεξεργασία (μόνο δικού του) | US-06 |
| DELETE | `/api/beneficiaries/{id}` | Customer | Διαγραφή (μόνο δικού του) | US-06 |
| GET | `/api/admin/users?page=&pageSize=` | Admin | Σελιδοποιημένη λίστα χρηστών | US-07 |

Το πλήρες προτεινόμενο συμβόλαιο των admin routes βρίσκεται στην [ενότητα 5.1](#51-συμβόλαιο-admin-api--πρόταση-προς-συμφωνία-kan-51). Οι κωδικοί απόκρισης ακολουθούν τον πίνακα του `Result` στην ενότητα 3.3.

### 5.1 Συμβόλαιο Admin API — πρόταση προς συμφωνία (KAN-51)

Η παρακάτω πρόταση ορίζει το λειτουργικό εύρος για τη διαχείριση χρηστών και λογαριασμών. Είναι το συμβόλαιο σχεδιασμού του KAN-51 και χρειάζεται επιβεβαίωση από το ζευγάρι της εργασίας πριν αρχίσουν τα επόμενα tickets.

#### Επιτρεπόμενες ενέργειες

- Προβολή σελιδοποιημένης λίστας χρηστών και λογαριασμών ενός συγκεκριμένου χρήστη.
- Αλλαγή ρόλου χρήστη μεταξύ `Customer` και `Admin`.
- Άνοιγμα νέου λογαριασμού για υπάρχοντα χρήστη. Το υπόλοιπο αρχικοποιείται πάντα σε `0.00`.
- Δεν υποστηρίζονται διαγραφή χρηστών/λογαριασμών, κλείσιμο λογαριασμού ή απευθείας αλλαγή υπολοίπου. Οι μεταβολές υπολοίπου πρέπει να προκύπτουν από συναλλαγές.

#### Endpoints και DTOs

| Μέθοδος | Διαδρομή | Request | Επιτυχής απόκριση | Σφάλματα |
|---|---|---|---|---|
| `GET` | `/api/admin/users?page=1&pageSize=20` | — | `200 OK`, `PagedResponse<AdminUserDto>` | `401`, `403`, `400` |
| `GET` | `/api/admin/users/{userId}` | — | `200 OK`, `AdminUserDto` | `401`, `403`, `404` |
| `GET` | `/api/admin/users/{userId}/accounts?page=1&pageSize=20` | — | `200 OK`, `PagedResponse<AdminAccountDto>` | `401`, `403`, `404`, `400` |
| `PATCH` | `/api/admin/users/{userId}/role` | `ChangeUserRoleRequest` | `200 OK`, `AdminUserDto` | `401`, `403`, `404`, `400`, `409` |
| `POST` | `/api/admin/users/{userId}/accounts` | `CreateAccountRequest` | `201 Created`, `AdminAccountDto` | `401`, `403`, `404`, `400`, `409` |

Τα JSON πεδία είναι camelCase. Τα DTOs ορίζονται ως εξής:

```text
AdminUserDto          { id: int, username: string, role: "Customer" | "Admin", accountCount: int }
ChangeUserRoleRequest { role: "Customer" | "Admin" }
CreateAccountRequest  { iban: string, currency: string }
AdminAccountDto       { id: int, iban: string, currency: string }
PagedResponse<T>      { items: T[], page: int, pageSize: int, totalCount: int }
```

`AdminUserDto` και `AdminAccountDto` είναι response DTOs. Το `AdminUserDto` δεν περιλαμβάνει ποτέ `PasswordHash`. Το `AdminAccountDto` δεν περιλαμβάνει υπόλοιπο· οι admin λίστες εκθέτουν μόνο τα στοιχεία που χρειάζονται για την αναγνώριση του λογαριασμού. Το `ChangeUserRoleRequest` περιέχει μόνο τον νέο ρόλο· το `userId`-στόχος βρίσκεται στη διαδρομή. Το `CreateAccountRequest` περιέχει IBAN και κωδικό νομίσματος ISO 4217· δεν δέχεται `userId` ή αρχικό υπόλοιπο από το body. Το `AccountDto` παραμένει για τις customer routes. Το κοινό `PagedResponse<T>` βρίσκεται στο `WebBanking.Contracts.Common` και επαναχρησιμοποιείται από όλες τις λίστες.

Για λίστες, το `page` αρχίζει από το `1` και το `pageSize` είναι από `1` έως `100`. Αν λείπουν τα query parameters, ισχύουν `page=1` και `pageSize=20`. Αποδεκτές τιμές role στο JSON είναι μόνο τα ονόματα `Customer` και `Admin`, όχι αριθμητικές τιμές.

| Περίπτωση | HTTP αποτέλεσμα |
|---|---|
| Λανθασμένο paging, body, role, IBAN ή currency | `400 Bad Request` |
| `userId` που δεν υπάρχει | `404 Not Found` |
| IBAN που υπάρχει ήδη | `409 Conflict` |
| Αλλαγή που θα αφαιρούσε τον ρόλο από τον τελευταίο Admin | `409 Conflict` |

Ένας Admin μπορεί να υποβαθμίσει τον δικό του λογαριασμό εφόσον παραμείνει τουλάχιστον ένας άλλος Admin. Το invariant είναι να υπάρχει πάντα τουλάχιστον ένας Admin.

Τα HTTP error responses έχουν ενιαίο JSON σχήμα `{ "message": "..." }` χωρίς ευαίσθητα στοιχεία. Το `ErrorType` του εσωτερικού `Result` αντιστοιχεί στον HTTP status της ενότητας 3.3 και δεν περιλαμβάνεται στο response body.

#### Κριτήρια πρόσβασης (RBAC)

Οι παρακάτω περιπτώσεις ισχύουν για κάθε διαδρομή `/api/admin/*` και ελέγχονται στο API, ανεξάρτητα από το αν η UI εμφανίζει ή αποκρύπτει τη σελίδα διαχείρισης:

| Κατάσταση αιτήματος | Αναμενόμενο αποτέλεσμα |
|---|---|
| Χωρίς JWT ή με άκυρο/ληγμένο JWT | `401 Unauthorized` |
| Έγκυρο JWT με ρόλο `Customer` | `403 Forbidden` |
| Έγκυρο JWT με ρόλο `Admin` και έγκυρο αίτημα | Η ενέργεια εκτελείται με `200 OK` ή `201 Created` |
| Έγκυρο JWT με ρόλο `Admin`, αλλά ανύπαρκτο `userId` | `404 Not Found` |
| Έγκυρο JWT με ρόλο `Admin`, αλλά μη έγκυρο body ή paging | `400 Bad Request` |
| Έγκυρο JWT με ρόλο `Admin`, αλλά σύγκρουση μοναδικού IBAN ή προστασίας τελευταίου Admin | `409 Conflict` |

Η ταυτότητα του ενεργού χρήστη προέρχεται αποκλειστικά από τα επαληθευμένα JWT claims. Το `userId` στη διαδρομή δηλώνει τον χρήστη-στόχο και ελέγχεται από το service. Δεν γίνεται δεκτό `userId` από το body για να καθοριστεί ο ενεργός Admin. Κάθε endpoint πρέπει να έχει `[Authorize(Roles = "Admin")]`.

#### Επιβεβαίωση πριν από τα επόμενα tickets

Το ζευγάρι επιβεβαιώνει το παραπάνω MVP συμβόλαιο ή καταγράφει συγκεκριμένες αλλαγές εδώ πριν ξεκινήσουν τα KAN-52, KAN-53, KAN-54 και KAN-55. Το KAN-51 αφορά σχεδιασμό και τεκμηρίωση· οι διαδρομές παραπάνω δεν δηλώνουν ότι έχουν ήδη υλοποιηθεί.

---

## 6. Frontend (Blazor WebAssembly)

- Σελίδες: Σύνδεση / Εγγραφή, Λογαριασμοί, Μεταφορά, Ιστορικό, Δικαιούχοι, Διαχείριση (μόνο `Admin`).
- `ApiClient`: ένα typed `HttpClient` που προσθέτει το JWT, επιστρέφει `Result<T>` και στέλνει τον χρήστη στη σύνδεση σε `401`.
- DTOs (requests και responses) σε κοινό class library `WebBanking.Contracts/`, που αναφέρεται από το frontend και το backend. Έτσι τα συμβόλαια API δεν αποκλίνουν.
- Το JWT αποθηκεύεται σε `sessionStorage` (κλειδί `webbanking.auth.session`) μέσω JS interop. Είναι ανά tab. Βλ. ανοιχτά θέματα.

---

## 7. Δομή του repository

```text
WebBankingApp/
├── WebBanking.slnx               # Λύση με τα 4 projects
├── README.md                     # Η μοναδική τεκμηρίωση
├── docker-compose.yml            # PostgreSQL 16 για τοπική ανάπτυξη
├── .env.example                  # Πρότυπο ρυθμίσεων (το .env δεν ανεβαίνει)
├── .editorconfig
├── .gitignore
├── .github/                      # Templates για PR και issues
├── database/                     # Seed data και βοηθητικά scripts
├── WebBanking.Api/               # ASP.NET Core Web API
│   ├── Controllers/              # HTTP endpoints, μετατροπή Result → HTTP
│   ├── Services/                 # Κανόνες εφαρμογής
│   │   └── Interfaces/           # Interfaces repositories και UnitOfWork
│   └── Data/                     # AppDbContext, entities, repositories, migrations
├── WebBanking.Client/            # Blazor WebAssembly
├── WebBanking.Contracts/         # DTOs, Result<T> και Error κοινά για client και API
└── WebBanking.Tests/             # xUnit tests
    ├── Infrastructure/           # Κοινά fixtures: Testcontainers PostgreSQL, WebApplicationFactory, Playwright
    ├── Tests/                    # Integration tests
    └── E2ETests/                 # End-to-end tests με Playwright για .NET
```

---

## 8. Εκτέλεση τοπικά

Build της λύσης:

```bash
dotnet build WebBanking.slnx
```

Ρυθμίσεις:

```bash
cp .env.example .env
```

Εκκίνηση της βάσης (απαιτείται Docker σε λειτουργία) και έλεγχος υγείας:

```bash
docker compose up -d --wait db
docker compose ps
docker compose exec db sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "select 1"'
```

Τερματισμός της βάσης (τα δεδομένα διατηρούνται) ή πλήρης επαναφορά (σβήνει τα δεδομένα):

```bash
docker compose down
docker compose down -v
```

Εφαρμογή migrations και εκτέλεση του API. Το .NET δεν διαβάζει το `.env`, οπότε το connection string δίνεται ως μεταβλητή περιβάλλοντος (με τις τιμές του `.env`):

```bash
export ConnectionStrings__Default="Host=localhost;Port=5432;Database=webbanking;Username=webbanking;Password=<POSTGRES_PASSWORD>"
```

Νέο migration μετά από αλλαγή στα entities: `dotnet ef migrations add <Όνομα> --project WebBanking.Api --output-dir Data/Migrations`. Όλες οι εντολές `dotnet ef` χρειάζονται το `ConnectionStrings__Default`, αλλιώς σταματούν με μήνυμα σφάλματος.


```bash
dotnet ef database update --project WebBanking.Api
dotnet run --project WebBanking.Api
```

Εκκίνηση του frontend σε άλλο terminal:

```bash
dotnet run --project WebBanking.Client
```

Tests:

Τα integration tests ξεκινούν PostgreSQL με Testcontainers, οπότε χρειάζονται Docker σε λειτουργία. Τα e2e tests κατεβάζουν μόνα τους τον Chromium την πρώτη φορά, κάνουν publish το Blazor client σε προσωρινό φάκελο (κάθε εκτέλεση, περίπου 30 δευτερόλεπτα) και ξεκινούν το API, που στα tests σερβίρει και τα αρχεία του client.

```bash
dotnet test WebBanking.Tests
dotnet test WebBanking.Tests --filter "FullyQualifiedName~.Tests.Tests"
dotnet test WebBanking.Tests --filter "FullyQualifiedName~E2ETests"
```

Η πρώτη εντολή τρέχει όλα τα tests, η δεύτερη μόνο τα integration και η τρίτη μόνο τα e2e.

---

## 9. Ποιότητα και ασφάλεια

- Κανένα μυστικό (κωδικοί, `JWT_SECRET`) στο repo. Ρυθμίσεις μόνο μέσω `.env`.
- Κωδικοί μόνο ως hash.
- Όλα τα inputs επικυρώνονται στο backend (μήκη, μορφή IBAN, θετικό ποσό).
- Το EF Core παραμετροποιεί τα queries. Δεν γίνεται σύνθεση SQL από strings.
- Το CORS επιτρέπει μόνο την origin του frontend.
- Σε παραγωγή: HTTPS για όλη την επικοινωνία.

### Μορφή κώδικα και UI

- **Μορφή κώδικα:** ισχύει το `.editorconfig` (εσοχές, κωδικοποίηση, τέλη γραμμών). Πριν από κάθε PR ο κώδικας πρέπει να είναι σε αυτή τη μορφή.
- **UI:** ενιαία εμφάνιση σε όλες τις σελίδες (ίδια χρώματα, ίδια θέση μενού και κουμπιών). Η εφαρμογή λειτουργεί σε desktop και κινητό χωρίς οριζόντια κύλιση.
- **Μηνύματα:** τα σφάλματα του backend εμφανίζονται στη UI ως φιλικά μηνύματα, από το `Result<T>`.

### Tests

Δεν απαιτούνται unit tests. Απαιτούνται **αυτοματοποιημένα integration tests** μέχρι το τέλος του εξαμήνου. Τα tests τρέχουν πριν ολοκληρωθεί κάθε sprint· ένα story δεν θεωρείται ολοκληρωμένο αν δεν περνούν.

- **Integration (`WebBanking.Tests/Tests/`):** xUnit με `WebApplicationFactory` σε δοκιμαστική βάση PostgreSQL. Καλύπτουν: εγγραφή και σύνδεση, μεταφορά με επαρκές και ανεπαρκές υπόλοιπο, `401` / `403` / `404`, CRUD δικαιούχων.
- **End-to-end (`WebBanking.Tests/E2ETests/`):** Playwright για .NET (xUnit) για τις βασικές ροές από το UI. Τα `AuthFlowE2ETests` και `LogoutE2ETests` καλύπτουν σύνδεση (επιτυχής και με λάθος κωδικό), αποσύνδεση, ανακατεύθυνση από προστατευμένη σελίδα στο `/login` και διαγραφή του token από το `sessionStorage` (και μετά από reload ή Back), καθώς και το κλείσιμο του μενού μετά την αποσύνδεση σε οθόνη κινητού.

#### CI (GitHub Actions)

Το workflow `.github/workflows/ci.yml` τρέχει σε κάθε PR και σε κάθε push στο `main`:

1. `dotnet restore` και `dotnet build` για ολόκληρη τη λύση.
2. Εγκατάσταση του Chromium για τα end-to-end tests.
3. `dotnet test` με όλα τα tests (integration και end-to-end). Τα integration tests ανεβάζουν PostgreSQL με Testcontainers, οπότε το runner χρειάζεται Docker (υπάρχει στο `ubuntu-latest`).

Κανόνες:

- Ένα PR γίνεται merge μόνο όταν το CI είναι πράσινο και το έχει εγκρίνει τουλάχιστον ένα άλλο μέλος.
- Μετά από κάθε merge στο `main`, το CI τρέχει ξανά. Αν αποτύχει, η αποκατάσταση είναι προτεραιότητα πάνω από νέα features.

---

## 10. Συνεργασία

### Ομάδα

Κάθε ομάδα έχει 4 μέλη. Η δήλωση γίνεται στο [αρχείο συμμετοχών 2025-26](ΣΥΝΔΕΣΜΟΣ_ΑΡΧΕΙΟΥ_ΣΥΜΜΕΤΟΧΩΝ).

| Μέλος | GitHub |
|---|---|
| ΟΝΟΜΑ ΕΠΩΝΥΜΟ | @username |
| ΟΝΟΜΑ ΕΠΩΝΥΜΟ | @username |
| ΟΝΟΜΑ ΕΠΩΝΥΜΟ | @username |
| ΟΝΟΜΑ ΕΠΩΝΥΜΟ | @username |

### Branches

- `main`: σταθερός και παραδοτέος κώδικας. Χωρίς άμεσα commits.
- `feature/<περιγραφή>`: νέα λειτουργία (π.χ. `feature/money-transfer`).
- `fix/<περιγραφή>`: διόρθωση σφάλματος.
- `docs/<περιγραφή>`: αλλαγές τεκμηρίωσης.

Κάθε branch αντιστοιχεί σε μία user story.

### Commits

Μικρά, συχνά commits με περιγραφικό μήνυμα στα ελληνικά, σε προστακτική ή παρελθοντικό χρόνο. Π.χ.: `Προσθήκη endpoint μεταφοράς χρημάτων`, `Διόρθωση υπολογισμού υπολοίπου μετά από ανάληψη`.

### Pull requests

1. Branch από το `main`.
2. Push και PR (το template συμπληρώνεται αυτόματα).
3. Σύνδεση με τη story: `Closes #αριθμός`.
4. Τουλάχιστον ένα μέλος κάνει review πριν το merge.
5. Μετά το merge, διαγραφή του branch.

### Κανόνες κώδικα

- Αρχιτεκτονική 3 επιπέδων: Controllers → Services → Repositories.
- DI παντού. Χωρίς `new` για services μέσα σε controllers.
- Πρόσβαση στη βάση μόνο μέσω EF Core και repositories.
- Κανένα μυστικό στο repo.

### Ροή sprint

- Διάρκεια 15 ημέρες. Κάθε sprint έχει στήλη ή ετικέτα στο board με τα stories του.
- Sprint planning: επιλογή stories από το backlog της ενότητας 2.
- Review και retrospective στο τέλος κάθε sprint.

---

## 11. Καταγραφή χρήσης AI

Στο project χρησιμοποιήσαμε εργαλεία AI σε αρκετά σημεία: για κώδικα, για tests, για reviews και για να οργανώνουμε τα tasks στο Jira. Εδώ γράφουμε πού τα χρησιμοποιήσαμε, πώς ελέγξαμε τι μας έδωσαν και τι τελικά κρατήσαμε. Γράφουμε και τις φορές που κάτι δεν μας άρεσε και το πετάξαμε ή το αλλάξαμε.

Τι συμφωνήσαμε μεταξύ μας:

- Τίποτα από AI δεν μπαίνει στο `main` χωρίς να το έχει διαβάσει κάποιος από εμάς και χωρίς review από άλλο μέλος στο PR.
- Όποιος χρησιμοποιεί AI σε ένα PR, προσθέτει μια γραμμή στον πίνακα στο ίδιο PR.
- Στη στήλη «Πώς το ελέγξαμε» γράφουμε τι κάναμε στην πράξη: διαβάσαμε τον κώδικα, τρέξαμε tests, δοκιμάσαμε την εφαρμογή.
- Στη στήλη «Τι κρατήσαμε» γράφουμε αν το κρατήσαμε όπως ήταν, αν το αλλάξαμε ή αν το απορρίψαμε, και γιατί.
- Δεν βάζουμε ποτέ σε prompt κωδικούς, tokens ή το αρχείο `.env`.

### 11.1 Ποια εργαλεία χρησιμοποιήσαμε

| Εργαλείο | Ποιος | Για ποιο πράγμα | Πώς το ελέγχουμε |
|---|---|---|---|
| Claude Code | Βασίλης, Πάνος | Κώδικας, tests, τεκμηρίωση | Διαβάζουμε το diff, τρέχουμε `dotnet test` και περιμένουμε review από άλλο μέλος |
| Codex | Σάρα | Κώδικας και Playwright tests (π.χ. το branch `codex/KAN-23-...`) | Το ίδιο: διαβάζουμε το diff, τρέχουμε tests, review |
| Gemini | Θεοφανία | Κώδικας και tests | Το ίδιο: διαβάζουμε το diff, τρέχουμε tests, review |
| GitHub Copilot (review + Autofix) | Πάνος | Επισήμανε ένα πρόβλημα στα e2e tests και πρότεινε τη διόρθωση (`f94a640`) | Το είδαμε στο review του PR #3 |
| Jira MCP | Όλοι | Μοιράζαμε και ενημερώναμε τα tasks στο board KAN πιο γρήγορα | Ο καθένας κοιτάζει το board μετά από κάθε αλλαγή |
| GitHub MCP | Όλοι | Διαβάζαμε και σχολιάζαμε τα PR των άλλων πιο εύκολα | Το approve το πατάει πάντα άνθρωπος |
| CodeRabbit | Τρέχει μόνο του σε κάθε PR (#3–#28) | Κάνει ένα πρώτο αυτόματο review | Όποιος άνοιξε το PR αποφασίζει για κάθε σχόλιο αν θα το διορθώσει. Για merge χρειάζεται πάντα έγκριση από μέλος της ομάδας |

### 11.2 Τι κάναμε αναλυτικά

| # | Ημερομηνία | Ποιος | Εργαλείο | Τι χρειαζόμασταν | Τι ζητήσαμε (prompt) | Πώς το ελέγξαμε | Τι κρατήσαμε | Απόδειξη |
|---|---|---|---|---|---|---|---|---|
| 1 | 2026-11-18 | Βασίλης | Claude Code + Jira MCP | Να δω ποια tasks έχω και σε τι κατάσταση είναι, και να φτιάξω το branch για το KAN-58 | «go on my jira and tells me what tasks are assigned to me» | Τα ξανακοίταξα μόνος μου στο board | Το κράτησα | Board KAN |
| 2 | 2026-11-19 | Βασίλης | Claude Code | Entities `User` και `Account` (KAN-24) | «Continue the work in progress on feature/KAN-24-user-account-entities … finish what's started» | Έτρεξα `dotnet build` χωρίς σφάλματα. Στο review ο Πάνος ζήτησε το `Role` να γίνει enum και το `Balance` να γίνει `decimal(18,2)`, και τα διόρθωσα στο `18f3562` | Το κράτησα με αλλαγές, γιατί η πρώτη εκδοχή είχε το `Role` ως string | [#6](https://github.com/vassiliskitsos/WebBankingApp/pull/6), [`18f3562`](https://github.com/vassiliskitsos/WebBankingApp/commit/18f3562) |
| 3 | 2026-11-19 | Βασίλης | Claude Code + GitHub | Review στο PR της σελίδας εγγραφής (S1-01) | «check the pr request thats been assigned to me s1-01 … approve it with a short comment» | Πριν το merge πρόσεξα ότι είχαμε δύο DTOs για την εγγραφή (`RegisterRequest` και `RegisterFormModel`). Το AI δεν το είχε πιάσει | Το κράτησα με αλλαγές: τα διπλά DTOs διορθώθηκαν στο #9 | [#8](https://github.com/vassiliskitsos/WebBankingApp/pull/8), [#9](https://github.com/vassiliskitsos/WebBankingApp/pull/9) |
| 4 | 2026-11-19 | Πάνος | GitHub Copilot (review + Autofix) | Υποδομή για integration και E2E tests (S1-22, KAN-61) | — (αυτόματη πρόταση πάνω στο σχόλιο του review) | Το Copilot στο review είδε ότι αν τρέξουν δύο E2E μαζί, μοιράζονται τον ίδιο φάκελο publish. Το Autofix έδωσε μοναδικό φάκελο ανά εκτέλεση. Η Θεοφανία έτρεξε τοπικά build και τα Playwright tests πριν το approve | Το κράτησε | [`f94a640`](https://github.com/vassiliskitsos/WebBankingApp/commit/f94a640), [#3](https://github.com/vassiliskitsos/WebBankingApp/pull/3) |
| 5 | 2026-11-19 | Σάρα | Codex | Dependency Injection και JWT authentication στο backend (KAN-60) | _(συμπληρώνει η Σάρα)_ | Ο Πάνος στο review ζήτησε διορθώσεις, μεταξύ άλλων στα line endings του `Program.cs`. Η Σάρα τις έκανε και πρόσθεσε tests για το JWT | Το κράτησε με αλλαγές | [#5](https://github.com/vassiliskitsos/WebBankingApp/pull/5), [`6182ece`](https://github.com/vassiliskitsos/WebBankingApp/commit/6182ece) |
| 6 | 2026-11-19 | Θεοφανία | Gemini | Result pattern και κοινά DTOs (KAN-59) | _(συμπληρώνει η Θεοφανία)_ | Ο Πάνος βρήκε 4 θέματα, π.χ. ότι το `Error` δεν είχε το πεδίο που περιγράφει το README. Η Θεοφανία τα διόρθωσε και πρόσθεσε τα `ContractsTests` | Το κράτησε με αλλαγές | [#7](https://github.com/vassiliskitsos/WebBankingApp/pull/7), [`a3cbc49`](https://github.com/vassiliskitsos/WebBankingApp/commit/a3cbc49), [`fde501d`](https://github.com/vassiliskitsos/WebBankingApp/commit/fde501d) |
| 7 | 2026-11-20 | Βασίλης | Claude Code | `AppDbContext`, EF configurations και migration `InitialCreate` (KAN-25) | «create s1-12 branch from main and start on AppDbContext», «ok go ahead and add the migration» | Πριν δεχτώ το migration ζήτησα να μου εξηγήσει τι κάνει. Τα `DatabaseSchemaTests` τρέχουν σε Testcontainers και στο CI. Η Σάρα πρότεινε στο review δύο αλλαγές (έλεγχο του SQLSTATE `23505` και το design-time connection) και τις έκανα στο `7ac8bb6` | Το κράτησα με αλλαγές | [#12](https://github.com/vassiliskitsos/WebBankingApp/pull/12), [`7ac8bb6`](https://github.com/vassiliskitsos/WebBankingApp/commit/7ac8bb6) |
| 8 | 2026-11-20 | Πάνος | Claude Code | CI με GitHub Actions: build, tests και Playwright (KAN-62) | _(συμπληρώνει ο Πάνος)_ | Η Σάρα έλεγξε στο review ότι το workflow κάνει restore, build, εγκατάσταση Chromium, τρέχει τα tests και ανεβάζει τα αποτελέσματα | Το κράτησε | [#10](https://github.com/vassiliskitsos/WebBankingApp/pull/10) |
| 9 | 2026-11-20 | Θεοφανία | Gemini | Σελίδα σύνδεσης με επικύρωση (S1-06) | _(συμπληρώνει η Θεοφανία)_ | Ο Πάνος είδε ότι οι κανόνες επικύρωσης γράφονταν δεύτερη φορά στη φόρμα. Η Θεοφανία την έβαλε να ελέγχεται απευθείας με το `LoginRequest`, και ο Πάνος καθάρισε ένα κομμάτι που δεν χρησιμοποιούνταν | Το κράτησε με αλλαγές | [#11](https://github.com/vassiliskitsos/WebBankingApp/pull/11), [`5d3044c`](https://github.com/vassiliskitsos/WebBankingApp/commit/5d3044c), [`d5c8552`](https://github.com/vassiliskitsos/WebBankingApp/commit/d5c8552) |
| 10 | 2026-11-21 | Σάρα | Codex | Σύνδεση με JWT (KAN-20) | _(συμπληρώνει η Σάρα)_ | Έκανα review: σωστά επίπεδα και καλά integration tests. Ζήτησα μόνο μικροδιορθώσεις, π.χ. `dotnet format` | Το κράτησε | [#15](https://github.com/vassiliskitsos/WebBankingApp/pull/15) |
| 11 | 2026-11-22 | Θεοφανία | CodeRabbit | Review του typed `ApiClient` (S1-08). Το CodeRabbit σημείωσε ως «Critical» ότι ο auth-state provider δεν ήταν δηλωμένος στο DI | — (αυτόματο review) | Το διόρθωσε μέσα σε λίγα λεπτά και πρόσθεσε tests στο `AuthTokenStoreAndLoginRenderTests` | Κρατήσαμε το σχόλιο | [σχόλιο](https://github.com/vassiliskitsos/WebBankingApp/pull/18#discussion_r4659946055), [`d866184`](https://github.com/vassiliskitsos/WebBankingApp/commit/d866184), [#18](https://github.com/vassiliskitsos/WebBankingApp/pull/18) |
| 12 | 2026-11-23 | Βασίλης | Claude Code + Jira MCP | Integration tests ότι κάθε χρήστης βλέπει μόνο τους δικούς του λογαριασμούς στο `GET /api/accounts` (KAN-28) | «start working on kan28, create a branch and move it in progress in jira» | Το AI βρήκε ότι 4 tests υπήρχαν ήδη από το KAN-26, οπότε πρόσθεσα μόνο όσα σενάρια έλειπαν. Τρέχουν σε πραγματικό backend και PostgreSQL (Testcontainers), το CI ήταν πράσινο και έκανε review ο Πάνος | Το κράτησα | [#23](https://github.com/vassiliskitsos/WebBankingApp/pull/23) |
| 13 | 2026-11-23 | Θεοφανία | Gemini | Typed `ApiClient` στο Blazor και σύνδεση του login με το API (S1-08) | _(συμπληρώνει η Θεοφανία)_ | Τρεις γύροι review από τον Πάνο (CORS, auth-state provider, ενημέρωση στο 401) και σχόλια από το CodeRabbit. Στο τέλος περνούσαν 15/15 unit και bUnit tests | Το κράτησε με αρκετές αλλαγές | [#18](https://github.com/vassiliskitsos/WebBankingApp/pull/18), [`068a2e3`](https://github.com/vassiliskitsos/WebBankingApp/commit/068a2e3) |
| 14 | 2026-11-23 | Πάνος | Claude Code | Ενημέρωση του UI στο logout (KAN-29) | _(συμπληρώνει ο Πάνος)_ | Στο review του άφησα 6 σχόλια. Τα διόρθωσε στο `22fbe49`, π.χ. το Font Awesome μπήκε τοπικά αντί από CDN | Το κράτησε με αλλαγές | [#20](https://github.com/vassiliskitsos/WebBankingApp/pull/20), [`22fbe49`](https://github.com/vassiliskitsos/WebBankingApp/commit/22fbe49) |
| 15 | 2026-11-23 | Βασίλης | Claude Code + GitHub | Reviews σε PR των άλλων | «review kan-26» | Διάβαζα τον κώδικα και το σχόλιο πριν σταλεί. Σε μερικά reviews έμεινε η υπογραφή «Generated by Claude Code» | Τα κράτησα | [#17](https://github.com/vassiliskitsos/WebBankingApp/pull/17), [#20](https://github.com/vassiliskitsos/WebBankingApp/pull/20), [#21](https://github.com/vassiliskitsos/WebBankingApp/pull/21), [#22](https://github.com/vassiliskitsos/WebBankingApp/pull/22) |
| 16 | 2026-11-24 | Βασίλης | Claude Code + Jira MCP | Playwright E2E tests για login, logout και προστατευμένη σελίδα (KAN-31) | «start working on kan31, create a branch and move it in progress in jira», «based on panos replie redo it» | Τρέχουν στο `E2EFixture` με πραγματικό backend και το CI ήταν πράσινο. Ο Πάνος άφησε 4 σχόλια στο review και τα διόρθωσα στο `331f1d8` | Το κράτησα με αλλαγές | [#24](https://github.com/vassiliskitsos/WebBankingApp/pull/24), [`331f1d8`](https://github.com/vassiliskitsos/WebBankingApp/commit/331f1d8) |
| 17 | 2026-11-25 | Σάρα | Codex | Playwright: εγγραφή → σύνδεση → λογαριασμοί (KAN-23) | _(συμπληρώνει η Σάρα)_ | Έκανα review: όλη η διαδρομή περνάει από τις πραγματικές φόρμες και το test περιμένει την απάντηση του `GET /api/accounts` | Το κράτησε | [#26](https://github.com/vassiliskitsos/WebBankingApp/pull/26) |
| 18 | 2026-11-27 | Σάρα | Codex | Unit tests για login και έκδοση JWT (KAN-22) | _(συμπληρώνει η Σάρα)_ | Στο review φάνηκε ότι ένας έλεγχος στο log θα περνούσε ακόμα κι αν δεν γραφόταν τίποτα. Η Σάρα πρόσθεσε έλεγχο ότι το log δεν είναι άδειο | Το κράτησε με αλλαγές | [#25](https://github.com/vassiliskitsos/WebBankingApp/pull/25), [`e6c36dd`](https://github.com/vassiliskitsos/WebBankingApp/commit/e6c36dd) |
| 19 | 2026-11-27 | Πάνος | Claude Code | Οργάνωση των interfaces σε φακέλους και χωρισμός των `.razor` σε code-behind | _(συμπληρώνει ο Πάνος)_ | Έκανα review: έλεγξα ότι ο κώδικας που μεταφέρθηκε στα `.razor.cs` είναι ίδιος με πριν | Το κράτησε | [#27](https://github.com/vassiliskitsos/WebBankingApp/pull/27) |
| 20 | 2026-11-27 | Πάνος | Claude Code | Διόρθωση εκκίνησης σε τοπικό περιβάλλον και τεκμηρίωση API με Scalar | _(συμπληρώνει ο Πάνος)_ | Review και πράσινο CI | Το κράτησε | [#28](https://github.com/vassiliskitsos/WebBankingApp/pull/28) |
| 21 | 2026-11-30 | Βασίλης | Claude Code | Πρώτο σχέδιο αυτής της ενότητας (KAN-63) | «start working on the ai usage record», «i also want it to be in greek» | Έλεγξα κάθε γραμμή με το `git log`, τα PR και τα σχόλια των reviews | Αναμένεται το review | [#29](https://github.com/vassiliskitsos/WebBankingApp/pull/29) |
| 22 | 2026-12-12 | Βασίλης | Claude Code + Jira MCP | API integration tests για μεταφορές με Testcontainers: rollback και ταυτόχρονα HTTP requests (KAN-38) | «start working on kan-38» | Το AI βρήκε ότι τα περισσότερα status codes υπήρχαν ήδη στα `TransfersApiTests`. Διάλεξα να γίνει το rollback με trigger μόνο στη βάση του test αντί για mock repository, για να μείνει όλος ο κώδικας πραγματικός. Έτρεξα τοπικά 174/174 non-E2E tests | Αναμένεται το review | [#41](https://github.com/vassiliskitsos/WebBankingApp/pull/41) |

Οι γραμμές του Πάνου, της Σάρας και της Θεοφανίας γράφτηκαν από όσα φαίνονται στα PR: reviews, commits και tests. Ο καθένας συμπληρώνει το prompt του και διορθώνει τη γραμμή του αν κάποιο κομμάτι δεν έγινε με AI. Αν κάτι το απορρίψατε, γράψτε το κι αυτό, μαζί με τον λόγο.

---

## 12. Sprints

Για κάθε sprint καταγράφουμε το sprint review, το retrospective, την κατάσταση στο board και τα στοιχεία που ζητά η εκφώνηση για το Scrum και τη χρήση AI. Η ροή του sprint περιγράφεται στην ενότητα 10 και η πλήρης καταγραφή χρήσης AI στην ενότητα 11.

### 12.1 Sprint 1 — Review και απολογισμός

#### Sprint Review

Το increment του Sprint 1 καλύπτει την εγγραφή πελάτη, τη σύνδεση με JWT, την προβολή των δικών του λογαριασμών και την αποσύνδεση. Στο live demo από το `main`, με πραγματικό API και PostgreSQL, δημιουργούμε νέο χρήστη από τη φόρμα εγγραφής, συνδεόμαστε και ανοίγουμε τους **Λογαριασμούς**. Η σελίδα φορτώνει και εμφανίζει την αναμενόμενη κενή λίστα για τον νέο χρήστη. Στη συνέχεια αποσυνδεόμαστε και δοκιμάζουμε λάθος κωδικό για να δείξουμε το μήνυμα αποτυχίας.

| Ιστορία | Τι παραδόθηκε | Αποδείξεις στο repository |
| --- | --- | --- |
| [KAN-6 — Εγγραφή](https://panoskentros.atlassian.net/browse/KAN-6) | Εγγραφή με μοναδικό username, επικύρωση και αποθήκευση του κωδικού ως hash. | [Endpoint #14](https://github.com/vassiliskitsos/WebBankingApp/pull/14) · [Integration tests #22](https://github.com/vassiliskitsos/WebBankingApp/pull/22) |
| [KAN-7 — Σύνδεση](https://panoskentros.atlassian.net/browse/KAN-7) | Σύνδεση από τη φόρμα, έκδοση JWT μετά την επαλήθευση του κωδικού και μήνυμα για λανθασμένα credentials. | [JWT #15](https://github.com/vassiliskitsos/WebBankingApp/pull/15) · [Σύνδεση UI και API #18](https://github.com/vassiliskitsos/WebBankingApp/pull/18) · [Unit tests #25](https://github.com/vassiliskitsos/WebBankingApp/pull/25) |
| [KAN-8 — Λογαριασμοί](https://panoskentros.atlassian.net/browse/KAN-8) | Προβολή λογαριασμών και υπολοίπων με έλεγχο ιδιοκτησίας στο API. | [Σελίδα #19](https://github.com/vassiliskitsos/WebBankingApp/pull/19) · [Έλεγχος ιδιοκτησίας #23](https://github.com/vassiliskitsos/WebBankingApp/pull/23) · [Πλήρης διαδρομή Playwright #26](https://github.com/vassiliskitsos/WebBankingApp/pull/26) |
| [KAN-9 — Αποσύνδεση](https://panoskentros.atlassian.net/browse/KAN-9) | Εκκαθάριση της συνεδρίας και ανακατεύθυνση στη σύνδεση κατά την πρόσβαση σε προστατευμένη σελίδα μετά το logout. | [Εκκαθάριση JWT #21](https://github.com/vassiliskitsos/WebBankingApp/pull/21) · [Playwright #24](https://github.com/vassiliskitsos/WebBankingApp/pull/24) |

#### Retrospective

- **Τι πήγε καλά:** Η χρήση πραγματικού API και PostgreSQL στα integration και E2E tests επέτρεψε να ελεγχθούν τόσο η πλήρης διαδρομή του χρήστη όσο και η ιδιοκτησία των λογαριασμών.
- **Τι δεν πήγε καλά:** Τα login unit tests πέρασαν στο PR τους, αλλά το πρώτο build στο `main` μετά το merge απέτυχε επειδή τα tests αναφέρονταν σε namespaces που είχαν αλλάξει. Επιπλέον, ο τίτλος του PR #22 ανέφερε KAN-23, ενώ η εργασία S1-05 αντιστοιχεί στο KAN-18.
- **Τι αλλάζουμε στο Sprint 2:** Πριν από το merge, επανελέγχουμε τα PR που επηρεάζονται από αλλαγές σε κοινά interfaces. Κλείνουμε το Jira ticket αφού ελέγξουμε το CI στο `main` και καταγράψουμε τους συνδέσμους του PR και του run στο σωστό ticket.

#### Κατάσταση του Sprint 1 στο Jira

Στον έλεγχο της **1ης Δεκεμβρίου 2026**, το Sprint 1 ήταν ακόμη ενεργό και είχε **5 από 5 tickets σε Done**. Περιείχε τις τέσσερις ιστορίες του increment και το KAN-63 για την τεκμηρίωση. Κατά τον έλεγχο δεν υπήρχε ατελές ticket προς επιστροφή στο product backlog. Το επίσημο κλείσιμο του sprint και η καταγραφή του τελικού Sprint Report εκκρεμούν. [Sprint 1 board](https://panoskentros.atlassian.net/jira/software/c/projects/KAN/boards/34)

Η προβλεπόμενη διάρκεια είναι 15 ημέρες. Στο Jira καταχωρίστηκαν ημερομηνίες 26 Νοεμβρίου έως 2 Δεκεμβρίου 2026. Η διαφορά χρειάζεται επιβεβαίωση από την ομάδα πριν οριστικοποιηθεί το report.

#### Έλεγχος των merges

Τα PR #24, #25 και #26 είχαν τουλάχιστον μία έγκριση το καθένα και επιτυχή έλεγχο **Build and test** πριν από το merge. Για το KAN-22 πέρασαν επίσης 17 στοχευμένα tests και 115 tests της πλήρους τοπικής σουίτας. Ο έλεγχος των endorsements και του CI έγινε για αυτά τα τρία PR. Η διασταύρωση των approvals για τα υπόλοιπα PR του πίνακα εκκρεμεί.

Μετά το merge του #25, το CI του `main` εντόπισε σφάλματα μεταγλώττισης για τα `IUserRepository` και `IJwtTokenService`. Επόμενο run στο `main` πέρασε. [Αποτυχία μετά το merge](https://github.com/vassiliskitsos/WebBankingApp/actions/runs/46020384792) · [Επιτυχής επανέλεγχος](https://github.com/vassiliskitsos/WebBankingApp/actions/runs/46025980716)

#### AI Usage Appendix — Sprint 1

Σύνοψη για το Sprint 1. Η αναλυτική καταγραφή ανά μέλος και PR βρίσκεται στην ενότητα 11.

- **Εργαλείο και χρήση:** Χρησιμοποιήθηκε Codex για τη συγγραφή tests στα KAN-22 και KAN-23, την εκτέλεσή τους και τη διασταύρωση των αποτελεσμάτων με GitHub και Jira.
- **Αντιπροσωπευτικά prompts:** «Έλεγξε ότι το `IJwtTokenService` καλείται μόνο όταν πετυχαίνει η επαλήθευση» και «Πρόσθεσε ένα Playwright test που συμπληρώνει τη φόρμα εγγραφής, συνδέεται από τη φόρμα login και ανοίγει το `/accounts`».
- **Τι έγινε δεκτό:** Χωριστά unit tests για `LoginService` και `JwtTokenService`, καθώς και επαναχρησιμοποίηση του `E2EFixture` με πραγματικό API, PostgreSQL και Chromium.
- **Τι εξειδικεύτηκε:** Το browser test επιβεβαιώνει τον συνδεδεμένο χρήστη από τον χαιρετισμό και ελέγχει τόσο το HTTP `200` του προστατευμένου endpoint όσο και την κενή λίστα του νέου χρήστη.
- **Τι αποκλείστηκε:** Το υπό προϋπόθεση σενάριο ανενεργού χρήστη, επειδή το `User` entity δεν υποστηρίζει ενεργή ή ανενεργή κατάσταση.
- **Επαλήθευση και προβλήματα:** Τα tests ελέγχθηκαν τοπικά και στο GitHub Actions. Η αρχική κάλυψη εγγραφής και σύνδεσης σε επίπεδο API άφηνε κενό στην πλήρη διαδρομή μέσα από τις φόρμες. Το νέο Playwright test κάλυψε αυτό το κενό. Ο επανέλεγχος μετά το merge εντόπισε επίσης το πρόβλημα με τα namespaces στα login tests.

#### Προετοιμασία του Sprint 2

Το scope του Sprint 2 περιλαμβάνει συναλλαγές, ιστορικό συναλλαγών, δικαιούχους και λειτουργίες διαχείρισης. Η προτεινόμενη σειρά για τους δικαιούχους είναι η εξής:

| Task | Κριτήριο ολοκλήρωσης |
| --- | --- |
| KAN-45 | Το entity `Beneficiary` συνδέεται με τον ιδιοκτήτη μέσω foreign key. Το EF migration εφαρμόζεται σε δοκιμαστική βάση και η σειρά του έχει συντονιστεί με το migration συναλλαγών του KAN-35. |
| KAN-46 | Repository και service χρησιμοποιούν τον συνδεδεμένο χρήστη για την πρόσβαση στους δικαιούχους. Οι συμβάσεις που χρειάζεται το KAN-47 συμφωνούνται πριν από την υλοποίηση των endpoints. |
| KAN-49 | Τα unit tests επαληθεύουν τις επιτρεπόμενες ενέργειες του service και ότι ένας χρήστης δεν μπορεί να προσπελάσει δικαιούχο άλλου χρήστη. |
| KAN-51 | Η ομάδα συμφωνεί τις λειτουργίες admin, τα DTOs, τα HTTP status codes και τους κανόνες πρόσβασης πριν ξεκινήσει η υλοποίηση. |

Στον έλεγχο του Jira εμφανίζονταν το project board `KAN board` και το Scrum board του Sprint 1. Η οριστικοποίηση του sprint backlog και η δημιουργία ξεχωριστού board για το Sprint 2 εκκρεμούν. Το product backlog παραμένει στο project board.

#### Ατομική προετοιμασία για την παρουσίαση

- **Endpoint:** Το `POST /api/auth/login` αναζητά τον χρήστη, επαληθεύει τον κωδικό με βάση το αποθηκευμένο hash και εκδίδει JWT μόνο σε επιτυχία.
- **Business rule:** Το `GET /api/accounts` επιστρέφει μόνο τους λογαριασμούς του χρήστη που ταυτοποιήθηκε από το JWT.
- **Entity:** Το `User` αποθηκεύει το username, το password hash και τον ρόλο. Το `Account` συνδέεται με τον ιδιοκτήτη του.
- **Test:** Το Playwright δημιουργεί χρήστη από τη φόρμα, συνδέεται με τα ίδια στοιχεία, ανοίγει τους λογαριασμούς και επαληθεύει την επιτυχή απόκριση του πραγματικού API και το αποτέλεσμα που εμφανίζει η σελίδα.

Η ατομική κατανόηση επιβεβαιώνεται με σύντομη πρόβα στην οποία κάθε μέλος εξηγεί ένα από τα παραπάνω σημεία και απαντά σε μία ερώτηση από την ομάδα.

---

## 13. Παραδοτέο (checklist βαθμολογίας)

| Πεδίο | Μονάδες | Έτοιμο |
|---|---|---|
| Ύπαρξη και συστηματική χρήση αποθετηρίου κώδικα | 1 | ☐ |
| Ύπαρξη εργαλείου για την παρακολούθηση των sprints και ουσιαστική χρήση Scrum | 1.5 | ☐ |
| Αρχιτεκτονική SPA + RESTful backend, σαφής διαχωρισμός layers και χρήση Dependency Injection | 1.5 | ☐ |
| Χρήση ORM (EF Core) και σωστό data model σε σχεσιακή βάση δεδομένων | 1 | ☐ |
| Ύπαρξη και εκτέλεση αυτοματοποιημένων tests (unit, API integration, E2E) | 2 | ☐ |
| Λειτουργική εφαρμογή, ποιότητα κώδικα, UI look & feel και δυνατότητα επίδειξης | 2 | ☐ |
| AI Usage Appendix | 1 | ☐ |
| **Σύνολο** | **10** | |

Για να περάσει η εργασία χρειάζεται προβιβάσιμος βαθμός σε **κάθε** πεδίο του πίνακα.

Υπενθυμίσεις:

- ☐ Δήλωση ομάδας στο αρχείο συμμετοχών
- ☐ Πρόσβαση στον διδάσκοντα αν το repo είναι ιδιωτικό
- ☐ Η εφαρμογή τρέχει στον browser
- ☐ User stories, backlog και board ενημερωμένα ανά sprint
- ☐ Integration και E2E tests με Testcontainers και πραγματικό backend, πριν το τέλος του εξαμήνου
- ☐ Κάθε μέλος μπορεί να εξηγήσει τον κώδικα, τα tests, το API, το data model και πώς ελέγξαμε τη χρήση AI

---

## 14. Ανοιχτά θέματα

| Θέμα | Τρέχουσα πρόταση | Σχόλιο |
|---|---|---|
| Ρόλοι | `Role` ως enum στο `User` | Με δύο ρόλους, το enum αρκεί. |
| Αποθήκευση JWT στον browser | `sessionStorage` μέσω JS interop | Ανά tab. Παραμένει ευάλωτο σε XSS. Να αποφασιστεί από την ομάδα. |
| Ανάκληση JWT μετά το logout | Όχι στη φάση 1 | Το JWT είναι stateless. Μετά το logout, ένα αντιγραμμένο token ισχύει μέχρι τη λήξη του. Η ανάκληση θα απαιτούσε denylist ή token version. |
| Refresh tokens | Όχι στη φάση 1 | Το JWT λήγει μετά `JWT_EXPIRES_MINUTES`. |
| Νόμισμα | Ένα νόμισμα ανά λογαριασμό, μεταφορά μόνο στο ίδιο νόμισμα | Η μετατροπή νομισμάτων είναι εκτός πεδίου. |
| Μεταφορές εκτός συστήματος | Εκτός πεδίου | Το `ToAccountId` είναι ξένο κλειδί. |
