import { TableClient, odata, RestError } from '@azure/data-tables';

/** A stored document and the tag a replace must name, so two requests never overwrite each other. */
export interface Stored<T> {
  value: T;
  etag: string;
}

/**
 * Where the server keeps its documents: a table, a partition and a row key name each one. Azure Table Storage in
 * the cloud ({@link TableStore}), an in-memory map in the tests ({@link MemoryStore}).
 */
export interface Store {
  get<T>(table: string, partition: string, row: string): Promise<Stored<T> | undefined>;

  /** Adds a document; false when one is already there. */
  insert<T>(table: string, partition: string, row: string, value: T): Promise<boolean>;

  /** Replaces a document if it is still the one that was read; false when another request changed it first. */
  replace<T>(table: string, partition: string, row: string, value: T, etag: string): Promise<boolean>;

  /** Writes a document whether or not one is there. */
  upsert<T>(table: string, partition: string, row: string, value: T): Promise<void>;

  remove(table: string, partition: string, row: string): Promise<void>;

  /** Every document in a partition. */
  list<T>(table: string, partition: string): Promise<Array<{ row: string; value: T }>>;
}

/** The tables the server uses. */
export const Tables = {
  players: 'Players',
  bans: 'Bans',
  rounds: 'Rounds',
  openRounds: 'OpenRounds',
  soloRounds: 'SoloRounds',
  soloDays: 'SoloDays',
  roundDays: 'RoundDays',
  purchases: 'Purchases',
  orders: 'Orders',
  links: 'Links',
  meta: 'Meta',
} as const;

/** The documents in memory, for the tests and a quick local try. */
export class MemoryStore implements Store {
  private readonly documents = new Map<string, { json: string; etag: string }>();
  private version = 0;

  private static key(table: string, partition: string, row: string): string {
    return table + '\u0000' + partition + '\u0000' + row;
  }

  async get<T>(table: string, partition: string, row: string): Promise<Stored<T> | undefined> {
    const found = this.documents.get(MemoryStore.key(table, partition, row));
    return found ? { value: JSON.parse(found.json) as T, etag: found.etag } : undefined;
  }

  async insert<T>(table: string, partition: string, row: string, value: T): Promise<boolean> {
    const key = MemoryStore.key(table, partition, row);
    if (this.documents.has(key)) {
      return false;
    }

    this.documents.set(key, { json: JSON.stringify(value), etag: this.nextTag() });
    return true;
  }

  async replace<T>(table: string, partition: string, row: string, value: T, etag: string): Promise<boolean> {
    const key = MemoryStore.key(table, partition, row);
    const found = this.documents.get(key);
    if (!found || found.etag !== etag) {
      return false;
    }

    this.documents.set(key, { json: JSON.stringify(value), etag: this.nextTag() });
    return true;
  }

  async upsert<T>(table: string, partition: string, row: string, value: T): Promise<void> {
    this.documents.set(MemoryStore.key(table, partition, row), { json: JSON.stringify(value), etag: this.nextTag() });
  }

  async remove(table: string, partition: string, row: string): Promise<void> {
    this.documents.delete(MemoryStore.key(table, partition, row));
  }

  async list<T>(table: string, partition: string): Promise<Array<{ row: string; value: T }>> {
    const prefix = table + '\u0000' + partition + '\u0000';
    const rows: Array<{ row: string; value: T }> = [];
    for (const [key, found] of this.documents) {
      if (key.startsWith(prefix)) {
        rows.push({ row: key.slice(prefix.length), value: JSON.parse(found.json) as T });
      }
    }

    return rows;
  }

  private nextTag(): string {
    this.version++;
    return 'v' + this.version;
  }
}

interface Entity {
  partitionKey: string;
  rowKey: string;
  data: string;
}

/** The documents in Azure Table Storage: one entity per document, the document as JSON in its "data" column. */
export class TableStore implements Store {
  private readonly clients = new Map<string, Promise<TableClient>>();

  constructor(private readonly connectionString: string) {}

  async get<T>(table: string, partition: string, row: string): Promise<Stored<T> | undefined> {
    const client = await this.client(table);
    try {
      const entity = await client.getEntity<Entity>(partition, row);
      return { value: JSON.parse(entity.data) as T, etag: entity.etag };
    } catch (error) {
      if (statusOf(error) === 404) {
        return undefined;
      }

      throw error;
    }
  }

  async insert<T>(table: string, partition: string, row: string, value: T): Promise<boolean> {
    const client = await this.client(table);
    try {
      await client.createEntity<Entity>({ partitionKey: partition, rowKey: row, data: JSON.stringify(value) });
      return true;
    } catch (error) {
      if (statusOf(error) === 409) {
        return false;
      }

      throw error;
    }
  }

  async replace<T>(table: string, partition: string, row: string, value: T, etag: string): Promise<boolean> {
    const client = await this.client(table);
    try {
      await client.updateEntity<Entity>({ partitionKey: partition, rowKey: row, data: JSON.stringify(value) }, 'Replace', { etag });
      return true;
    } catch (error) {
      const status = statusOf(error);
      if (status === 412 || status === 404) {
        return false;
      }

      throw error;
    }
  }

  async upsert<T>(table: string, partition: string, row: string, value: T): Promise<void> {
    const client = await this.client(table);
    await client.upsertEntity<Entity>({ partitionKey: partition, rowKey: row, data: JSON.stringify(value) }, 'Replace');
  }

  async remove(table: string, partition: string, row: string): Promise<void> {
    const client = await this.client(table);
    try {
      await client.deleteEntity(partition, row);
    } catch (error) {
      if (statusOf(error) !== 404) {
        throw error;
      }
    }
  }

  async list<T>(table: string, partition: string): Promise<Array<{ row: string; value: T }>> {
    const client = await this.client(table);
    const rows: Array<{ row: string; value: T }> = [];
    for await (const entity of client.listEntities<Entity>({ queryOptions: { filter: odata`PartitionKey eq ${partition}` } })) {
      rows.push({ row: entity.rowKey ?? '', value: JSON.parse(entity.data ?? 'null') as T });
    }

    return rows;
  }

  /** The table's client, the table made on first use. */
  private client(table: string): Promise<TableClient> {
    let client = this.clients.get(table);
    if (!client) {
      const made = TableClient.fromConnectionString(this.connectionString, table, { allowInsecureConnection: this.connectionString.includes('UseDevelopmentStorage') || this.connectionString.includes('127.0.0.1') });
      client = made.createTable().then(() => made);
      this.clients.set(table, client);
    }

    return client;
  }
}

function statusOf(error: unknown): number | undefined {
  return error instanceof RestError ? error.statusCode : undefined;
}

/** Reads a document, changes it and writes it back, again from the top when another request got there first. */
export async function change<T>(
  store: Store,
  table: string,
  partition: string,
  row: string,
  make: () => T,
  edit: (value: T) => T | undefined,
): Promise<T> {
  for (let attempt = 0; attempt < 8; attempt++) {
    const found = await store.get<T>(table, partition, row);
    if (!found) {
      const fresh = edit(make());
      if (fresh === undefined) {
        return make();
      }

      if (await store.insert(table, partition, row, fresh)) {
        return fresh;
      }

      continue;
    }

    const edited = edit(found.value);
    if (edited === undefined) {
      return found.value;
    }

    if (await store.replace(table, partition, row, edited, found.etag)) {
      return edited;
    }
  }

  throw new Error('too many writers on ' + table + '/' + partition + '/' + row);
}
