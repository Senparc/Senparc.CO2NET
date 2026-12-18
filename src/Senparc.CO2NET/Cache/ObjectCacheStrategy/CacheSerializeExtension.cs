/*----------------------------------------------------------------
    Copyright (C) 2026 Senparc

    Filename: CacheSerializeExtension.cs
    File description: Provides unified JSON serialization and deserialization extension methods for cache objects


    Creation Identifier: Senparc - 20180613

    Modification Identifier: Senparc - 20260721
    Modification Description: v4.0.0 Implemented cache serialization with System.Text.Json and added JsonTypeInfo Native AOT overloads

    Modification Identifier: Senparc - 20260722
    Modification Description: v4.1.0 Annotated reflection-based cache methods and strengthened JsonTypeInfo Native AOT guidance

    Modification Identifier: Senparc - 20261218
    Modification Description: v4.2.1 Restored legacy cache wrapper reads, preserved direct JSON behavior, and added bounded polymorphic cache compatibility

----------------------------------------------------------------*/

using Senparc.CO2NET.Helpers.Serializers;
using System;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
#if NET8_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif

namespace Senparc.CO2NET.Cache
{
    /// <summary>
    /// Used to provide encapsulated objects for cache storage, including object type (Type) information
    /// </summary>
    /// <typeparam name="T"></typeparam>
    sealed internal class CacheWrapper<T>
    {
        public Type Type { get; set; }
        public T Object { get; set; }

        public CacheWrapper(T obj)
        {
            this.Object = obj;
            if (obj == null)
            {
                this.Type = typeof(object);//TODO: It is better to also determine the type
            }
            else
            {
                this.Type = obj.GetType();
            }
        }
    }

    /// <summary>
    /// Cache serialization extension methods, all (distributed) cache serialization and deserialization processes must use these methods for unified read and write
    /// </summary>
    public static class CacheSerializeExtension
    {
        #region CacheWrapper Solution（efficiency is 3-5 times lower than direct serialization, but still acceptable, comparable to binary serialization, the advantage is automatic type recognition

        ///// <summary>
        ///// Serialize to an object usable by the cache
        ///// </summary>
        ///// <param name="obj"></param>
        ///// <returns></returns>
        //public static string SerializeToCache<T>(this T obj)
        //{
        //    var cacheWarpper = new CacheWrapper<T>(obj);
        //    var json = SystemTextJsonSerializer.Serialize(cacheWarpper);
        //    return json;
        //}

        ///// <summary>
        ///// Deserialize from cache object to instance
        ///// </summary>
        ///// <param name="value"></param>
        ///// <returns></returns>
        //public static object DeserializeFromCache(this string value)
        //{
        //    var cacheWarpper = (CacheWrapper<object>)SystemTextJsonSerializer.Deserialize(value, typeof(CacheWrapper<object>));
        //    var obj = SystemTextJsonSerializer.Deserialize(SystemTextJsonSerializer.Serialize(cacheWarpper.Object), cacheWarpper.Type);
        //    return obj;
        //}

        ///// <summary>
        ///// Deserialize from cache object to instance (more efficient, recommended)
        ///// </summary>
        ///// <typeparam name="T"></typeparam>
        ///// <param name="value"></param>
        ///// <returns></returns>
        //public static T DeserializeFromCache<T>(this string value)
        //{
        //    var cacheWarpper = SystemTextJsonSerializer.Deserialize<CacheWrapper<T>>(value);
        //    return cacheWarpper.Object;
        //}

        #endregion

        #region Direct JSON serialization scheme

        /// <summary>
        /// Serialize to an object usable by the cache
        /// </summary>
        /// <param name="obj"></param>
        /// <returns></returns>
#if NET8_0_OR_GREATER
        [RequiresDynamicCode("Runtime JSON metadata may require dynamic code. Use SerializeToCache with JsonTypeInfo<T> for Native AOT.")]
        [RequiresUnreferencedCode("Runtime JSON metadata may be removed by trimming. Use SerializeToCache with JsonTypeInfo<T> for Native AOT.")]
#endif
        public static string SerializeToCache<T>(this T obj)
        {
            return SystemTextJsonSerializer.Serialize(obj);
        }

        /// <summary>
        /// Serialize to a cache string using source-generated metadata. This overload is Native AOT safe.
        /// </summary>
        public static string SerializeToCache<T>(this T obj, JsonTypeInfo<T> jsonTypeInfo)
        {
            return SystemTextJsonSerializer.Serialize(obj, jsonTypeInfo);
        }

        /// <summary>
        /// Deserialize from cache object to instance
        /// </summary>
        /// <param name="value"></param>
        /// <returns></returns>
#if NET8_0_OR_GREATER
        [RequiresDynamicCode("Runtime JSON metadata may require dynamic code. Use DeserializeFromCache with JsonTypeInfo<T> for Native AOT.")]
        [RequiresUnreferencedCode("Runtime JSON metadata may be removed by trimming. Use DeserializeFromCache with JsonTypeInfo<T> for Native AOT.")]
#endif
        public static object DeserializeFromCache(this string value, Type type = null)
        {
            if (TryDeserializeLegacyWrapper(value, type, out var legacyObject))
            {
                return legacyObject;
            }

            return SystemTextJsonSerializer.Deserialize(value, type);
        }

        /// <summary>
        /// Deserialize from cache object to instance (more efficient, recommended)
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="value"></param>
        /// <returns></returns>
#if NET8_0_OR_GREATER
        [RequiresDynamicCode("Runtime JSON metadata may require dynamic code. Use DeserializeFromCache with JsonTypeInfo<T> for Native AOT.")]
        [RequiresUnreferencedCode("Runtime JSON metadata may be removed by trimming. Use DeserializeFromCache with JsonTypeInfo<T> for Native AOT.")]
#endif
        public static T DeserializeFromCache<T>(this string value)
        {
            if (TryDeserializeLegacyWrapper(value, out T legacyObject))
            {
                return legacyObject;
            }

            return SystemTextJsonSerializer.Deserialize<T>(value);
        }

        /// <summary>
        /// Deserialize a cache string using source-generated metadata. This overload is Native AOT safe.
        /// </summary>
        public static T DeserializeFromCache<T>(this string value, JsonTypeInfo<T> jsonTypeInfo)
        {
            if (jsonTypeInfo == null)
            {
                throw new ArgumentNullException(nameof(jsonTypeInfo));
            }

            if (TryDeserializeLegacyWrapper(value, jsonTypeInfo, out T legacyObject))
            {
                return legacyObject;
            }

            return SystemTextJsonSerializer.Deserialize(value, jsonTypeInfo);
        }


        #endregion

        private static bool TryDeserializeLegacyWrapper<T>(string value, out T result)
        {
            result = default;
            if (!TryReadLegacyWrapper(value, typeof(T), out var typeName, out var objectJson))
            {
                return false;
            }

            if (string.Equals(objectJson, "null", StringComparison.Ordinal))
            {
                result = default;
                return true;
            }

            if (typeof(T) == typeof(object))
            {
                result = (T)SystemTextJsonSerializer.Deserialize(objectJson);
                return true;
            }

            var storedType = ResolveLoadedType(typeName);
            if (storedType != null && typeof(T).IsAssignableFrom(storedType))
            {
                result = (T)SystemTextJsonSerializer.Deserialize(objectJson, storedType);
                return true;
            }

            if (MatchesTypeName(typeName, typeof(T)))
            {
                result = SystemTextJsonSerializer.Deserialize<T>(objectJson);
                return true;
            }

            return false;
        }

        private static bool TryDeserializeLegacyWrapper(string value, Type targetType, out object result)
        {
            result = null;
            if (!TryReadLegacyWrapper(value, targetType, out var typeName, out var objectJson))
            {
                return false;
            }

            if (targetType == null || targetType == typeof(object))
            {
                result = string.Equals(objectJson, "null", StringComparison.Ordinal)
                    ? null
                    : SystemTextJsonSerializer.Deserialize(objectJson);
                return true;
            }

            if (string.Equals(objectJson, "null", StringComparison.Ordinal))
            {
                result = null;
                return true;
            }

            var storedType = ResolveLoadedType(typeName);
            if (storedType != null && targetType.IsAssignableFrom(storedType))
            {
                result = SystemTextJsonSerializer.Deserialize(objectJson, storedType);
                return true;
            }

            if (MatchesTypeName(typeName, targetType))
            {
                result = SystemTextJsonSerializer.Deserialize(objectJson, targetType);
                return true;
            }

            return false;
        }

        private static bool TryDeserializeLegacyWrapper<T>(string value, JsonTypeInfo<T> jsonTypeInfo, out T result)
        {
            result = default;
            if (!TryReadLegacyWrapper(value, typeof(T), out var typeName, out var objectJson))
            {
                return false;
            }

            if (string.Equals(objectJson, "null", StringComparison.Ordinal))
            {
                result = default;
                return true;
            }

            // A source-generated contract can safely read a wrapper whose stored type is
            // exactly the requested type. Derived types require their own registered
            // JsonTypeInfo and are handled by the corresponding caller-provided contract.
            if (!MatchesTypeName(typeName, typeof(T)))
            {
                return false;
            }

            result = SystemTextJsonSerializer.Deserialize(objectJson, jsonTypeInfo);
            return true;
        }

        private static bool TryReadLegacyWrapper(string value, Type targetType, out string typeName, out string objectJson)
        {
            typeName = null;
            objectJson = null;

            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(value, new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip
                });
            }
            catch (JsonException)
            {
                return false;
            }

            using (document)
            {
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("Type", out var typeProperty) ||
                    typeProperty.ValueKind != JsonValueKind.String ||
                    !root.TryGetProperty("Object", out var objectProperty) ||
                    HasDirectJsonMembers(targetType))
                {
                    return false;
                }

                typeName = typeProperty.GetString();
                objectJson = objectProperty.GetRawText();
                if (string.IsNullOrWhiteSpace(typeName))
                {
                    return false;
                }

                // A null legacy wrapper stores System.Object as its type. This is
                // the one wrapper shape that can be identified without activating a
                // type from cache data.
                return targetType == null ||
                       targetType == typeof(object) ||
                       IsObjectTypeName(typeName) ||
                       ResolveLoadedType(typeName) != null;
            }
        }

        private static bool HasDirectJsonMembers(Type targetType)
        {
            if (targetType == null || targetType == typeof(object))
            {
                return false;
            }

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
            return targetType.GetProperty("Type", flags) != null &&
                   (targetType.GetProperty("Object", flags) != null ||
                    targetType.GetField("Object", flags) != null);
        }

        private static bool IsObjectTypeName(string typeName)
        {
            return MatchesTypeName(typeName, typeof(object));
        }

        private static bool MatchesTypeName(string typeName, Type expectedType)
        {
            if (string.IsNullOrWhiteSpace(typeName) || expectedType == null)
            {
                return false;
            }

            var separator = FindAssemblySeparator(typeName);
            var fullName = (separator < 0 ? typeName : typeName.Substring(0, separator)).Trim();
            if (!string.Equals(fullName, expectedType.FullName, StringComparison.Ordinal))
            {
                return false;
            }

            if (separator < 0)
            {
                return true;
            }

            var assemblyName = GetSimpleAssemblyName(typeName.Substring(separator + 1));
            return string.Equals(assemblyName, expectedType.Assembly.GetName().Name, StringComparison.Ordinal);
        }

        private static Type ResolveLoadedType(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName))
            {
                return null;
            }

            var separator = FindAssemblySeparator(typeName);
            var fullName = (separator < 0 ? typeName : typeName.Substring(0, separator)).Trim();
            var assemblyName = separator < 0 ? null : GetSimpleAssemblyName(typeName.Substring(separator + 1));

            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assemblyName != null &&
                    !string.Equals(assembly.GetName().Name, assemblyName, StringComparison.Ordinal))
                {
                    continue;
                }

                var resolvedType = assembly.GetType(fullName, throwOnError: false, ignoreCase: false);
                if (resolvedType != null)
                {
                    return resolvedType;
                }
            }

            return null;
        }

        private static string GetSimpleAssemblyName(string assemblyName)
        {
            try
            {
                return new AssemblyName(assemblyName.Trim()).Name;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static int FindAssemblySeparator(string typeName)
        {
            var genericDepth = 0;
            for (var index = 0; index < typeName.Length; index++)
            {
                switch (typeName[index])
                {
                    case '[':
                        genericDepth++;
                        break;
                    case ']':
                        genericDepth--;
                        break;
                    case ',' when genericDepth == 0:
                        return index;
                }
            }

            return -1;
        }
    }
}
