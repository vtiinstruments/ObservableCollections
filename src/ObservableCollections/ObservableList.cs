using ObservableCollections.Internal;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace ObservableCollections
{
    public partial class ObservableList<T> : IList<T>, IReadOnlyObservableList<T>
    {
        readonly List<T> list;

        /// <summary>
        /// Guards the list.  Held by every operation on this type, <b>including while
        /// <see cref="CollectionChanged"/> is raised</b> — see the remarks there.
        /// </summary>
        public Lock SyncRoot { get; } = new();

        public ObservableList()
        {
            list = [];
        }

        public ObservableList(int capacity)
        {
            list = new List<T>(capacity);
        }

        public ObservableList(IEnumerable<T> collection)
        {
            list = [..collection];
        }

        public T this[int index]
        {
            get
            {
                lock (SyncRoot)
                {
                    return list[index];
                }
            }
            set
            {
                lock (SyncRoot)
                {
                    var oldValue = list[index];
                    list[index] = value;
                    CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Replace(value, oldValue, index, index));
                }
            }
        }

        public int Count
        {
            get
            {
                lock (SyncRoot)
                {
                    return list.Count;
                }
            }
        }

        public bool IsReadOnly => false;

        /// <summary>
        /// Raised after every mutation, <b>while <see cref="SyncRoot"/> is still held</b>, so handlers run
        /// inside the collection's lock.
        /// </summary>
        /// <remarks>
        /// <para>
        /// This is deliberate and load-bearing: the views are positional mirrors that snapshot the list and
        /// subscribe atomically (see <c>View</c>'s constructor) and then apply index-bearing events to that
        /// mirror.  Raising outside the lock would let two concurrent mutations deliver events in an order that
        /// no longer matches the list, and an index that does not describe the mirror is an
        /// <see cref="ArgumentOutOfRangeException"/> in whichever control is bound to it.
        /// </para>
        /// <para>
        /// The cost is on the handler's side: a handler must not take another lock, and must not call anything
        /// that does, because <see cref="GetEnumerator"/> and <see cref="ForEach"/> take this one — so any such
        /// handler declares a lock order that every projection of the collection declares in reverse.  That
        /// deadlocked the PowerDAQ server; see correction 41 in <c>docs/server-client-config.md</c>.  Debounce
        /// or otherwise marshal the work off the mutating thread instead.
        /// </para>
        /// </remarks>
        public event NotifyCollectionChangedEventHandler<T>? CollectionChanged;

        public void Add(T item)
        {
            lock (SyncRoot)
            {
                var index = list.Count;
                list.Add(item);
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Add(item, index));
            }
        }

        public void AddRange(IEnumerable<T> items)
        {
            lock (SyncRoot)
            {
                var index = list.Count;
                using (var xs = new CloneCollection<T>(items))
                {
                    // to avoid iterate twice, require copy before insert.
                    list.AddRange(xs.AsEnumerable());
                    CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Add(xs.Span, index));
                }
            }
        }

        public void AddRange(T[] items)
        {
            lock (SyncRoot)
            {
                var index = list.Count;
                list.AddRange(items);
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Add(items, index));
            }
        }

        public void AddRange(ReadOnlySpan<T> items)
        {
            lock (SyncRoot)
            {
                var index = list.Count; // starting index

#if NET8_0_OR_GREATER
                list.AddRange(items);
#else
                foreach (var item in items)
                {
                    list.Add(item);
                }
#endif

                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Add(items, index));
            }
        }

        public void Clear()
        {
            lock (SyncRoot)
            {
                list.Clear();
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Reset());
            }
        }

        public bool Contains(T item)
        {
            lock (SyncRoot)
            {
                return list.Contains(item);
            }
        }

        public void CopyTo(T[] array, int arrayIndex)
        {
            lock (SyncRoot)
            {
                list.CopyTo(array, arrayIndex);
            }
        }

        public IEnumerator<T> GetEnumerator()
        {
            lock (SyncRoot)
            {
                return list.ToList().GetEnumerator();
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        /// <summary>
        /// Runs <paramref name="action"/> over the live list while holding <see cref="SyncRoot"/>.
        /// </summary>
        /// <remarks>
        /// Unlike <see cref="GetEnumerator"/>, which copies and releases, this holds the lock for the whole
        /// traversal — so <paramref name="action"/> is under the same constraints as a
        /// <see cref="CollectionChanged"/> handler.
        /// </remarks>
        public void ForEach(Action<T> action)
        {
            lock (SyncRoot)
            {
                foreach (var item in list)
                {
                    action(item);
                }
            }
        }

        public int IndexOf(T item)
        {
            lock (SyncRoot)
            {
                return list.IndexOf(item);
            }
        }

        public void Insert(int index, T item)
        {
            lock (SyncRoot)
            {
                list.Insert(index, item);
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Add(item, index));
            }
        }

        public void InsertRange(int index, T[] items)
        {
            lock (SyncRoot)
            {
                list.InsertRange(index, items);
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Add(items, index));
            }
        }

        public void InsertRange(int index, IEnumerable<T> items)
        {
            lock (SyncRoot)
            {
                using (var xs = new CloneCollection<T>(items))
                {
                    list.InsertRange(index, xs.AsEnumerable());
                    CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Add(xs.Span, index));
                }
            }
        }

        public void InsertRange(int index, ReadOnlySpan<T> items)
        {
            lock (SyncRoot)
            {
#if NET8_0_OR_GREATER
                list.InsertRange(index, items);
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Add(items, index));
#else
                using (var xs = new CloneCollection<T>(items))
                {
                    list.InsertRange(index, xs.AsEnumerable());
                    CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Add(xs.Span, index));
                }
#endif
            }
        }

        public bool Remove(T item)
        {
            lock (SyncRoot)
            {
                var index = list.IndexOf(item);

                if (index >= 0)
                {
                    list.RemoveAt(index);
                    CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Remove(item, index));
                    return true;
                }
                else
                {
                    return false;
                }
            }
        }

        public void RemoveAt(int index)
        {
            lock (SyncRoot)
            {
                var item = list[index];
                list.RemoveAt(index);
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Remove(item, index));
            }
        }

        public void RemoveRange(int index, int count)
        {
            lock (SyncRoot)
            {
#pragma warning disable CS0436
                var range = CollectionsMarshal.AsSpan(list).Slice(index, count);
#pragma warning restore CS0436
                // require copy before remove
                using (var xs = new CloneCollection<T>(range))
                {
                    list.RemoveRange(index, count);
                    CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Remove(xs.Span, index));
                }
            }
        }

        public void Move(int oldIndex, int newIndex)
        {
            lock (SyncRoot)
            {
                var removedItem = list[oldIndex];
                list.RemoveAt(oldIndex);
                list.Insert(newIndex, removedItem);
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Move(removedItem, newIndex, oldIndex));
            }
        }

        public void Sort()
        {
            lock (SyncRoot)
            {
                list.Sort();
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Sort(0, list.Count, null));
            }
        }

        public void Sort(IComparer<T> comparer)
        {
            lock (SyncRoot)
            {
                list.Sort(comparer);
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Sort(0, list.Count, comparer));
            }
        }

        public void Sort(int index, int count, IComparer<T> comparer)
        {
            lock (SyncRoot)
            {
                list.Sort(index, count, comparer);
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Sort(index, count, comparer));
            }
        }

        public void Reverse()
        {
            lock (SyncRoot)
            {
                list.Reverse();
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Reverse(0, list.Count));
            }
        }

        public void Reverse(int index, int count)
        {
            lock (SyncRoot)
            {
                list.Reverse(index, count);
                CollectionChanged?.Invoke(NotifyCollectionChangedEventArgs<T>.Reverse(index, count));
            }
        }
    }
}
