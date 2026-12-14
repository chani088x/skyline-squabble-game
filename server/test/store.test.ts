import { describe, expect, it } from 'vitest';
import { MemoryStore, change, type Store } from '../src/store.js';

const Table = 'T';
const Partition = 'p';
const Row = 'r';

/** A store whose first replaces fail, as when another request wrote in between. */
function contended(inner: MemoryStore, failures: number): Store & { replaces: number } {
  let left = failures;
  const wrapped = Object.create(inner) as Store & { replaces: number };
  wrapped.replaces = 0;
  wrapped.replace = async (table, partition, row, value, etag) => {
    wrapped.replaces++;
    if (left > 0) {
      left--;
      await inner.upsert(table, partition, row, { count: 100 });
      return false;
    }

    return inner.replace(table, partition, row, value, etag);
  };
  return wrapped;
}

describe('MemoryStore', () => {
  it('test_insert_when_a_document_is_there_changes_nothing', async () => {
    const store = new MemoryStore();
    expect(await store.insert(Table, Partition, Row, { count: 1 })).toBe(true);
    expect(await store.insert(Table, Partition, Row, { count: 2 })).toBe(false);
    expect((await store.get<{ count: number }>(Table, Partition, Row))?.value.count).toBe(1);
  });

  it('test_replace_with_an_old_tag_is_refused', async () => {
    const store = new MemoryStore();
    await store.insert(Table, Partition, Row, { count: 1 });
    const first = await store.get<{ count: number }>(Table, Partition, Row);
    expect(await store.replace(Table, Partition, Row, { count: 2 }, first?.etag ?? '')).toBe(true);
    expect(await store.replace(Table, Partition, Row, { count: 3 }, first?.etag ?? '')).toBe(false);
    expect((await store.get<{ count: number }>(Table, Partition, Row))?.value.count).toBe(2);
  });

  it('test_list_gives_one_partition_only', async () => {
    const store = new MemoryStore();
    await store.insert(Table, Partition, 'a', 1);
    await store.insert(Table, Partition, 'b', 2);
    await store.insert(Table, 'other', 'c', 3);
    await store.insert('Other', Partition, 'd', 4);
    expect((await store.list<number>(Table, Partition)).map((each) => each.row).sort()).toEqual(['a', 'b']);
  });

  it('test_stored_document_is_a_copy', async () => {
    const store = new MemoryStore();
    const value = { count: 1 };
    await store.insert(Table, Partition, Row, value);
    value.count = 9;
    expect((await store.get<{ count: number }>(Table, Partition, Row))?.value.count).toBe(1);
  });
});

describe('change', () => {
  it('test_change_makes_the_document_when_there_is_none', async () => {
    const store = new MemoryStore();
    const result = await change<{ count: number }>(store, Table, Partition, Row, () => ({ count: 0 }), (value) => ({ count: value.count + 1 }));
    expect(result.count).toBe(1);
    expect((await store.get<{ count: number }>(Table, Partition, Row))?.value.count).toBe(1);
  });

  it('test_change_left_alone_writes_nothing', async () => {
    const store = new MemoryStore();
    const result = await change<{ count: number }>(store, Table, Partition, Row, () => ({ count: 0 }), () => undefined);
    expect(result.count).toBe(0);
    expect(await store.get(Table, Partition, Row)).toBeUndefined();
  });

  it('test_change_starts_again_from_what_another_request_wrote', async () => {
    const inner = new MemoryStore();
    await inner.insert(Table, Partition, Row, { count: 1 });
    const store = contended(inner, 1);
    const result = await change<{ count: number }>(store, Table, Partition, Row, () => ({ count: 0 }), (value) => ({ count: value.count + 1 }));
    expect(result.count).toBe(101);
    expect(store.replaces).toBe(2);
  });

  it('test_change_gives_up_when_it_never_gets_through', async () => {
    const inner = new MemoryStore();
    await inner.insert(Table, Partition, Row, { count: 1 });
    const store = contended(inner, 1000);
    await expect(change<{ count: number }>(store, Table, Partition, Row, () => ({ count: 0 }), (value) => ({ count: value.count + 1 }))).rejects.toThrow('too many writers');
  });
});
