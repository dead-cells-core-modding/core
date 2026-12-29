using HaxeProxy.Runtime;
using System;
using System.Collections.Generic;
using System.Text;

namespace ModCore.Utilities
{
    /// <summary>
    /// Provides helpers for reading keys from Haxe map types.
    /// </summary>
    public static class MapUtils
    {
        /// <summary>
        /// Returns the keys of a string map.
        /// </summary>
        /// <param name="map">The map to read keys from.</param>
        /// <returns>An enumerable over the keys in the map.</returns>
        public static IEnumerable<string> GetKeys( this dc.haxe.ds.StringMap map )
        {
            foreach (var v in (HaxeVirtual)((dynamic)map).keys())
            {
                yield return v;
            }

        }

        /// <summary>
        /// Returns the keys of an object map.
        /// </summary>
        /// <param name="map">The map to read keys from.</param>
        /// <returns>An enumerable over the keys in the map.</returns>
        public static IEnumerable<object> GetKeys( this dc.haxe.ds.ObjectMap map )
        {

            foreach (var v in (HaxeVirtual)((dynamic)map).keys())
            {
                yield return v;
            }

        }

        /// <summary>
        /// Returns the keys of an integer map.
        /// </summary>
        /// <param name="map">The map to read keys from.</param>
        /// <returns>An enumerable over the keys in the map.</returns>
        public static IEnumerable<int> GetKeys( this dc.haxe.ds.IntMap map )
        {

            foreach (var v in (HaxeVirtual)((dynamic)map).keys())
            {
                yield return v;
            }

        }

        /// <summary>
        /// Returns the keys of an enum value map.
        /// </summary>
        /// <param name="map">The map to read keys from.</param>
        /// <returns>An enumerable over the keys in the map.</returns>
        public static IEnumerable<dynamic> GetKeys( this dc.haxe.ds.EnumValueMap map )
        {

            foreach (var v in (HaxeVirtual)((dynamic)map).keys())
            {
                yield return v;
            }

        }
    }
}
