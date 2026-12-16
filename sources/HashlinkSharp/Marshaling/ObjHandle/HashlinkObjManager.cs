using Hashlink.Proxy;
using Hashlink.Proxy.Objects;
using ModCore.Events;
using ModCore.Events.Interfaces;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Hashlink.Marshaling.ObjHandle
{
    internal unsafe static class HashlinkObjManager
    {
        private struct ObjHandle
        {
            public bool valid;
            public nint hlPtr;
            public GCHandle weakRef;
            public HashlinkObjHandle? strongRef;

            public readonly HashlinkObjHandle? AliveHandle =>
                strongRef ?? (weakRef.IsAllocated ? weakRef.Target as HashlinkObjHandle : null);

            public void Free( bool clearWrapper = true )
            {
                Debug.Assert(valid); //
                Debug.Assert(hlPtr != 0);

                if (clearWrapper)
                {
                    var wrapperPtr = GetObjWrapperPtr((void*)hlPtr);
                    if (wrapperPtr != null)
                    {
                        *wrapperPtr = 0;
                    }
                }
                strongRef = null;
                if (weakRef.IsAllocated)
                {
                    weakRef.Target = null;
                }
                valid = false;
                hlPtr = 0;
            }
            public void Init( nint hlptr, object h )
            {
                valid = true;
                hlPtr = hlptr;
                strongRef = null;
                if (!weakRef.IsAllocated)
                {
                    weakRef = GCHandle.Alloc(h, GCHandleType.WeakTrackResurrection);
                }
                else
                {
                    weakRef.Target = h;
                }
            }
        }

        private static readonly List<ObjHandle[]> handlePages = [
            [], new ObjHandle[1]
            ]; // 0, 1, 2, 4, 8, 16, 32, 64, 128, 256, 512, 1024, 2048, ...
        private static ObjHandle[] currentHandlePage = handlePages[1];
        private static int currentHandlePageIndex = 1;
        private static int currentPageStartIndex = 0;
        private static int currentIndex = 0;

        private static readonly GCTrapObject gcTrapObj;
        private static readonly nint* gcTrapRoot = (nint*)NativeMemory.AllocZeroed(8);

        private class GCTrapObject : HashlinkString
        {
            public GCTrapObject() : base("gc protecting trap")
            {
            }
        }

        static HashlinkObjManager()
        {
            gcTrapObj = new GCTrapObject();
            gcTrapObj.MarkStateful();

            *gcTrapRoot = gcTrapObj.HashlinkPointer;

            hl_add_root(gcTrapRoot);


            EventSystem.AddReceiver(new NativeEventReceiver());
        }

        private class NativeEventReceiver : IEventReceiver, IOnNativeEvent
        {
            int IEventReceiver.Priority => -9999;

            private static nint[] rootsArray = [];
            private static int rootsCount;

            private static void SearchRoots( ref IOnNativeEvent.Event_gc_roots data )
            {
                int freeCount = 0;
                rootsCount = currentPageStartIndex + currentIndex;
                if (rootsArray.Length <= rootsCount)
                {
                    rootsArray = GC.AllocateArray<nint>(currentPageStartIndex + currentHandlePage.Length, true);
                }
                if (rootsCount == 0)
                {
                    data.nroots = 0;
                    return;
                }

                var hpidx = 0;
                var pageIndex = 0;
                var curPage = handlePages[0];
                for (int i = 0; i < rootsCount; i++)
                {
                    if (hpidx == curPage.Length)
                    {
                        curPage = handlePages[++pageIndex];
                        hpidx = 0;
                    }

                    ref var curHandle = ref curPage[hpidx++];

                    if (curHandle.valid && curHandle.AliveHandle is not null)
                    {
                        rootsArray[i] = curHandle.hlPtr;
                        continue;
                    }

                    Debug.Assert(curHandle.strongRef == null);
                    Debug.Assert(curHandle.weakRef.Target == null);

                    freeCount++;

                    //Find last alive obj
                    while (--rootsCount > i)
                    {
                        if (currentIndex == 0)
                        {
                            currentHandlePageIndex--;
                            currentHandlePage = handlePages[currentHandlePageIndex];
                            currentPageStartIndex = CalcPageStartIndex();
                            currentIndex = currentHandlePage.Length;
                        }
                        ref var h = ref currentHandlePage[--currentIndex];
                        if (h.valid && h.AliveHandle is HashlinkObjHandle hh)
                        {
                            if (hh.IsStateful)
                            {
                                h.strongRef = hh;
                            }
                            break;
                        }
                        else
                        {
                            if (h.valid)
                            {
                                h.Free();
                            }
                        }
                        freeCount++;
                    }

                    // Not found. End
                    if (rootsCount == i)
                    {
                        if (curHandle.valid)
                        {
                            if (currentIndex == 0)
                            {
                                currentHandlePageIndex--;
                                currentHandlePage = handlePages[currentHandlePageIndex];
                                currentPageStartIndex = CalcPageStartIndex();
                                currentIndex = currentHandlePage.Length;
                            }
                            currentIndex--;
                            Debug.Assert(Unsafe.AreSame(ref curHandle, ref currentHandlePage[currentIndex]));
                            curHandle.Free();
                        }
                        break;
                    }

                    //Swap
                    ref var old = ref currentHandlePage[currentIndex];

                    Debug.Assert(curHandle.weakRef.Target == null);
                    Debug.Assert(old.valid);
                    Debug.Assert(old.AliveHandle is not null);

                    if (curHandle.valid)
                    {
                        curHandle.Free();
                    }

                    (old, curHandle) = (curHandle, old);

                    Debug.Assert(!currentHandlePage[currentIndex].valid);

                    var hobjHandle = curHandle.AliveHandle;

                    Debug.Assert(hobjHandle != null);

                    hobjHandle.handleIndex = i;
                    rootsArray[i] = curHandle.hlPtr;
                }
                data.nroots = rootsCount;
                data.roots = (void**)Unsafe.AsPointer(ref rootsArray[0]);
            }

            private static void CleanStrongRef()
            {
                var freeCount = 0;
                var genCount = 0;
                for (int i = 0; i < rootsCount; i++)
                {
                    if (rootsArray[i] == 0)
                    {
                        ref var sr = ref GetObjHandle(i).strongRef;
                        if (sr != null)
                        {
                            Debug.Assert(sr.Target is not GCTrapObject);
                            if (sr.dontCollect)
                            {
                                throw new InvalidProgramException("A non-collectable strong reference was found in a free handle slot.");
                            }
                            freeCount++;
                            genCount += GC.GetGeneration(sr);
                            sr = null;
                        }
                    }
                }
                if (freeCount * 5 > rootsCount)
                {
                    GC.Collect(genCount / freeCount, GCCollectionMode.Optimized, false);
                }
            }

            void IOnNativeEvent.OnNativeEvent( IOnNativeEvent.Event ev )
            {
                if (ev.EventId == IOnNativeEvent.EventId.HL_EV_BEFORE_GC)
                {
                    gcLock.EnterWriteLock();
                    GC.Collect(1, GCCollectionMode.Optimized, true);
                }
                else if (ev.EventId == IOnNativeEvent.EventId.HL_EV_AFTER_GC)
                {
                    CleanStrongRef();
                    Debug.Assert(GetObjHandle(gcTrapObj.Handle!.handleIndex).strongRef != null);
                    gcLock.ExitWriteLock();

                }
                else if (ev.EventId == IOnNativeEvent.EventId.HL_EV_GC_SEARCH_ROOT)
                {
                    var r = (IOnNativeEvent.Event_gc_roots*)ev.Data;
                    SearchRoots(ref Unsafe.AsRef<IOnNativeEvent.Event_gc_roots>(r));
                }
            }
        }

        private static int CalcPageStartIndex()
        {
            if (currentHandlePageIndex == 0 ||
                currentHandlePageIndex == 1)
            {
                return 0;
            }
            return (1 << (currentHandlePageIndex - 1)) - 1;
        }

        private static ref ObjHandle AllocObjHandle( out int index )
        {
            try
            {
                _RE_ALLOC:
                gcLock.EnterReadLock();
                var curStart = currentPageStartIndex;
                var curArray = currentHandlePage;
                var curIdx = Interlocked.Increment(ref currentIndex) - 1;

                if (curIdx >= curArray.Length)
                {
                    gcLock.ExitReadLock();
                    gcLock.EnterWriteLock();

                    if (currentHandlePage != curArray)
                    {
                        //Realloc
                        gcLock.ExitWriteLock();
                        goto _RE_ALLOC;
                    }
                    //Next page
                    currentHandlePageIndex++;
                    if (handlePages.Count == currentHandlePageIndex)
                    {
                        handlePages.Add(new ObjHandle[curArray.Length * 2]);
                    }
                    currentPageStartIndex = CalcPageStartIndex();
                    currentIndex = 0;
                    currentHandlePage = handlePages[currentHandlePageIndex];

                    gcLock.ExitWriteLock();
                    goto _RE_ALLOC;

                }

                index = curStart + curIdx;
                return ref curArray[curIdx];
            }
            finally
            {
                gcLock.ExitReadLock();
            }
        }

        private static ref ObjHandle GetObjHandle( int index )
        {
            var pageIndex = index == 0 ?
                1 : (32 - BitOperations.LeadingZeroCount((uint)index + 1));
            var offset = index - ((1 << (pageIndex - 1)) - 1);
            var page = handlePages[pageIndex];

            return ref page[offset];
        }

        private static readonly ReaderWriterLockSlim gcLock = new();


        private static nint* GetObjWrapperPtr( void* ptr )
        {

            var size = HashlinkObjPtr.Get(ptr).GetMemSize();
            if (size <= 0)
            {
                return null;
            }
            var result = (nint*)((byte*)ptr + size - sizeof(void*));
            //PlatformTriple.Current.System.GetSizeOfReadableMemory((nint)result, nint.Size);
            return result;
        }

        public static HashlinkObjHandle? TryGetHandle( nint ptr )
        {
            if (ptr == 0)
            {
                return null;
            }

            var p = HashlinkObjPtr.Get(ptr);
            if (p.TypeKind < TypeKind.HBYTES)
            {
                return null;
            }

            return GetHandle(ptr);
        }

        private static HashlinkObjHandle? GetHandle( nint ptr )
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var p = HashlinkObjPtr.Get(ptr);
            if (p.TypeKind < TypeKind.HBYTES)
            {
                return null;
            }

            // Lock-free fast path for an existing handle. If the native GC
            // clears or recycles the handle slot while we read it, the weak
            // target is null or its native pointer does not match, so we fall
            // back to the locked path below.
            var fastWp = GetObjWrapperPtr((void*)ptr);
            if (fastWp == null)
            {
                return null;
            }
            var rawHandle = Volatile.Read(ref *fastWp);
            if (rawHandle != 0)
            {
                var gch = GCHandle.FromIntPtr(rawHandle);
                if (gch.Target is HashlinkObjHandle handle &&
                    handle.nativeHLPtr == ptr &&
                    // Stateful handles must publish strongRef from the locked path.
                    !handle.IsStateful)
                {
                    return handle;
                }
            }

            nint* wp;
            while (true)
            {
                gcLock.EnterReadLock();
                try
                {
                    wp = GetObjWrapperPtr((void*)ptr);
                    if (wp == null)
                    {
                        Debug.Assert(!hl_is_gc_ptr((void*)ptr));
                        return null;
                    }
                    if (*wp != 0)
                    {
                        var gch = GCHandle.FromIntPtr(*wp);
                        if (gch.Target is not HashlinkObjHandle handle)
                        {
                            *wp = 0;
                            continue;
                        }

                        Debug.Assert(handle.nativeHLPtr == ptr);


                        ref var h = ref GetObjHandle(handle.handleIndex);

                        Debug.Assert(h.valid);
                        Debug.Assert(h.hlPtr == ptr);
                        Debug.Assert(h.weakRef.Target == handle);

                        if (handle.Target != null)
                        {
                            Debug.Assert(*((nint*)ptr) == (nint)handle.Target.NativeType);
                        }

                        if (handle.IsStateful)
                        {
                            h.strongRef = handle;
                        }

                        return handle;
                    }
                }
                finally
                {
                    gcLock.ExitReadLock();
                }

                break;
            }

            //Alloc New Handle
            while (true)
            {
                ref var h = ref AllocObjHandle(out var handleIdx);

                var retry = false;
                gcLock.EnterReadLock();
                try
                {
                    if (h.valid)
                    {
                        continue;
                    }

                    Debug.Assert(!h.valid);
                    Debug.Assert(h.hlPtr == 0);
                    var handle = new HashlinkObjHandle(ptr, handleIdx);
                    h.Init(ptr, handle);
                    if (handle.IsStateful)
                    {
                        h.strongRef = handle;
                    }

                    if (Interlocked.CompareExchange(ref *wp, (nint)h.weakRef, 0) != 0)
                    {
                        h.Free(false);
                        retry = true;
                    }
                    else
                    {
                        return handle;
                    }
                }
                finally
                {
                    gcLock.ExitReadLock();
                }

                if (retry)
                {
                    return GetHandle(ptr);
                }
            }
        }
    }
}
