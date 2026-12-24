# Export Service

The Export Service keeps a copy of selected Asset Administration Shell (AAS) data in another system. It reads data from a **source** and creates, updates, or removes its copies in a **target**. The flow is one-way: changes in the target are not copied back to the source.

For example, a company can make product information available in a separate system without asking that system to read directly from its product database.

## The pieces

- **Source:** where the original information is available.
- **Target:** where the exported copies are kept.
- **Ownership record:** a list stored in PostgreSQL that remembers which items the Export Service manages and what it last exported. It is not the product data itself.
- **Schedule:** determines when the service checks for changes.

The service can export shells, submodels, their descriptors, and concept descriptions. A shell represents an asset, a submodel holds information about an aspect of it, a descriptor helps locate a shell or submodel, and a concept description explains the meaning of information.

## Complete workflow

```mermaid
flowchart TD
    Start["Scheduled time arrives"] --> Read["Read the next enabled type of information from the source"]
    Read --> ReadOK{"Source read succeeds?"}
    ReadOK -- No --> Stop["Stop the run; do not start remaining steps"]
    ReadOK -- Yes --> Compare["Compare each source item with the ownership record"]
    Compare --> Decision{"What does the record say?"}
    Decision -- "Not managed yet" --> Create["Create a copy in the target"]
    Decision -- "Managed and changed" --> Update["Update the target copy"]
    Decision -- "Managed and unchanged" --> Skip["Leave the copy unchanged"]
    Create --> Record["Record successful work in the ownership record"]
    Update --> Record
    Record --> More{"More enabled types?"}
    Skip --> More
    More -- Yes --> Read
    More -- No --> DeleteRead["Read the source again, in reverse type order"]
    DeleteRead --> DeleteReadOK{"Source read succeeds?"}
    DeleteReadOK -- No --> Stop
    DeleteReadOK -- Yes --> Missing["Find managed items missing from the source list"]
    Missing --> Verify["Check each missing item directly in the source"]
    Verify --> Gone{"Does the source confirm it is gone?"}
    Gone -- Yes --> Delete["Delete the target copy and remove its ownership record"]
    Gone -- "Still present or check fails" --> Keep["Keep the target copy and ownership record"]
    Delete --> MoreDelete{"More enabled types?"}
    Keep --> MoreDelete
    Missing -- "No missing items" --> MoreDelete
    MoreDelete -- Yes --> DeleteRead
    MoreDelete -- No --> Finish["Log the results and wait for the next scheduled run"]
    Stop --> Finish
```

Individual target operations or deletion checks can fail without stopping other items from being processed. Failed operations are reported in the logs. The diagram shows the usual path; a run can also be cancelled or reach its time limit.

## Creating and updating copies

1. At the scheduled time, the service reads each enabled type of information from the source.
2. For each item, it checks the ownership record:
   - **New to the service:** it attempts to create a copy in the target and records ownership after a successful creation.
   - **Already managed and changed:** it updates the target copy and records the new version.
   - **Already managed and unchanged:** it leaves the target copy alone.
3. If an unrelated target item already uses the same identifier, the service reports a conflict rather than overwriting it. There is a special case for descriptors automatically created by the target: the service can manage one when its ownership record shows that it created the corresponding shell or submodel.

The comparison is against the last exported source content, not a check for independent changes made in the target. For example, an unchanged source item is skipped even if someone has edited its target copy.

The default submodel source path is `/submodels?extent=withBlobValue`, so Blob values are included in exported copies. Administrators can change the path and its query parameters. Configured parameters are sent for both list and individual-item reads, so the source must support them on both endpoints. Removing `extent=withBlobValue` can cause Blob values to be omitted.

## Removing copies

After the creation and update pass finishes, the service checks for removals:

1. It reads each enabled source type again and finds previously managed items missing from the source list.
2. It asks the source for each missing item individually. Only if the source confirms that the item is not found does the service delete the target copy.
3. After the target deletion succeeds, the service removes the ownership record. If the target copy is already gone, it also removes the record.

If the item is still present or the individual check fails, the service keeps the target copy and its ownership record. A failed check is reported and can be retried on a later run. A failed source list read stops the remaining work rather than treating an unavailable source as empty. Work already completed is not rolled back.

The service deletes only items in its ownership record; it does not delete unrelated target data. Keep the PostgreSQL ownership record safe: losing it means the service no longer knows which existing copies it manages.

## Order and scheduling

The service creates or updates concept descriptions, submodels, submodel descriptors, shells, and shell descriptors in that order. It checks for deletions in the reverse order, so dependent information is removed first. Disabled source types are skipped.

By default, the service runs every five minutes and waits until the next scheduled time after starting. An optional startup run and the schedule can be configured. A run may contain failures or be stopped early, so check the logs rather than assuming every copy was updated.

## Try it

The [DPP API example](../../examples/AAS.TwinEngine.DPP-API/README.md) shows the Export Service working between a source and a target, with instructions for starting the example and checking its logs. For configuration and additional details, see the [Export Service wiki](https://github.com/AAS-TwinEngine/AAS.TwinEngine.DataEngine/wiki/Export-Service).
