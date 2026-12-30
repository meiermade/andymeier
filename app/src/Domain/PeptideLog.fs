module AndyMeier.Domain.PeptideLog

open System
open System.Linq
open System.Threading
open Marten

// A wall-clock observation, not a UTC instant. Approximation is part of the recorded value.
[<CLIMutable>]
type Entry =
    { Id: Guid
      Peptide: string
      Date: DateOnly
      Time: TimeOnly
      Approximate: bool
      Units: decimal
      Micrograms: decimal
      Observations: string }

let openStore (connection: string) =
    DocumentStore.For(fun (options: StoreOptions) ->
        options.Connection(connection)
        options.DatabaseSchemaName <- "personal_data"
        options.AutoCreateSchemaObjects <- JasperFx.AutoCreate.CreateOnly
        options.Schema.For<Entry>() |> ignore)

let list (store: IDocumentStore) (ct: CancellationToken) = task {
    use session = store.QuerySession()
    let! entries =
        session.Query<Entry>()
            .OrderByDescending(fun e -> e.Date)
            .ThenByDescending(fun e -> e.Time)
            .ThenBy(fun e -> e.Id)
            .ToListAsync(ct)
    return List.ofSeq entries
}

let get (store: IDocumentStore) (id: Guid) (ct: CancellationToken) = task {
    use session = store.QuerySession()
    let! entry = session.LoadAsync<Entry>(id, ct)
    return if isNull (box entry) then None else Some entry
}

let insert (store: IDocumentStore) (entry: Entry) (ct: CancellationToken) = task {
    use session = store.LightweightSession()
    session.Insert<Entry>([| entry |])
    do! session.SaveChangesAsync(ct)
}

let update (store: IDocumentStore) (entry: Entry) (ct: CancellationToken) = task {
    use session = store.LightweightSession()
    let! current = session.LoadAsync<Entry>(entry.Id, ct)
    if isNull (box current) then return false
    else
        session.Update<Entry>([| entry |])
        do! session.SaveChangesAsync(ct)
        return true
}

let delete (store: IDocumentStore) (id: Guid) (ct: CancellationToken) = task {
    use session = store.LightweightSession()
    let! current = session.LoadAsync<Entry>(id, ct)
    if isNull (box current) then return false
    else
        session.Delete<Entry>(id)
        do! session.SaveChangesAsync(ct)
        return true
}
