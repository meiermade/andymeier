module AndyMeier.Application.PeptideLog

open System
open System.Threading
open AndyMeier.Domain
open AndyMeier.Domain.PeptideLog

type Role = Admin | Reader

type Failure = Forbidden | NotFound | Invalid of string

[<CLIMutable>]
type Details =
    { Peptide: string
      Date: DateOnly
      Time: Nullable<TimeOnly>
      Approximate: Nullable<bool>
      Units: decimal
      Micrograms: decimal
      Observations: string }

let private validate id (input: Details) =
    if isNull (box input) || String.IsNullOrWhiteSpace input.Peptide || input.Peptide.Length > 100 then
        Error (Invalid "Enter a peptide name of up to 100 characters.")
    elif input.Date = DateOnly.MinValue || not input.Time.HasValue || not input.Approximate.HasValue then
        Error (Invalid "Provide the date, time and whether the time is approximate.")
    elif input.Time.Value.Ticks % TimeSpan.TicksPerMinute <> 0L then
        Error (Invalid "Record time to the minute.")
    elif input.Units <= 0M || input.Micrograms <= 0M then
        Error (Invalid "Units and micrograms must both be positive.")
    elif not (isNull input.Observations) && input.Observations.Length > 4000 then
        Error (Invalid "Keep observations to 4,000 characters or fewer.")
    else
        Ok { Id = id; Peptide = input.Peptide.Trim(); Date = input.Date; Time = input.Time.Value
             Approximate = input.Approximate.Value; Units = input.Units; Micrograms = input.Micrograms
             Observations = if isNull input.Observations then "" else input.Observations }

type ListRequest = { Role: Role }
type ListResponse = { Entries: Entry list }
type GetRequest = { Role: Role; Id: Guid }
type GetResponse = { Entry: Entry }
type CreateRequest = { Role: Role; Details: Details }
type CreateResponse = { Created: Entry }
type UpdateRequest = { Role: Role; Id: Guid; Details: Details }
type UpdateResponse = { Updated: Entry }
type DeleteRequest = { Role: Role; Id: Guid }
type DeleteResponse = { DeletedId: Guid }

type Service =
    { List: ListRequest -> CancellationToken -> System.Threading.Tasks.Task<ListResponse>
      Get: GetRequest -> CancellationToken -> System.Threading.Tasks.Task<Result<GetResponse, Failure>>
      Create: CreateRequest -> CancellationToken -> System.Threading.Tasks.Task<Result<CreateResponse, Failure>>
      Update: UpdateRequest -> CancellationToken -> System.Threading.Tasks.Task<Result<UpdateResponse, Failure>>
      Delete: DeleteRequest -> CancellationToken -> System.Threading.Tasks.Task<Result<DeleteResponse, Failure>> }

let create store : Service =
    { List = fun _ ct -> task {
          let! entries = PeptideLog.list store ct
          return { Entries = entries }
      }
      Get = fun request ct -> task {
          let! entry = PeptideLog.get store request.Id ct
          return match entry with Some e -> Ok { Entry = e } | None -> Error NotFound
      }
      Create = fun request ct -> task {
          if request.Role <> Admin then return Error Forbidden
          else
              match validate (Guid.NewGuid()) request.Details with
              | Error error -> return Error error
              | Ok entry ->
                  do! PeptideLog.insert store entry ct
                  return Ok { Created = entry }
      }
      Update = fun request ct -> task {
          if request.Role <> Admin then return Error Forbidden
          else
              match validate request.Id request.Details with
              | Error error -> return Error error
              | Ok entry ->
                  let! found = PeptideLog.update store entry ct
                  return if found then Ok { Updated = entry } else Error NotFound
      }
      Delete = fun request ct -> task {
          if request.Role <> Admin then return Error Forbidden
          else
              let! found = PeptideLog.delete store request.Id ct
              return if found then Ok { DeletedId = request.Id } else Error NotFound
      } }
