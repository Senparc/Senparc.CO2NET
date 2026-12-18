using Microsoft.VisualStudio.TestTools.UnitTesting;
using Senparc.CO2NET.Cache;
using Senparc.CO2NET.Cache.Redis;
using StackExchange.Redis;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Text.Json.Serialization;
using System.Threading;

namespace Senparc.CO2NET.Tests.Cache
{
    [TestClass]
    public class CacheSerializeExtensionTest
    {
        public class TestClass
        {
            public string ID { get; set; }
            public long Star { get; set; }
            public DateTime AddTime { get; set; }
            public Type Type { get; set; }
        }

        [TestMethod]
        public void CacheSerialization_ReadsLegacyWrapperAndDirectJson()
        {
            var payload = new TestClass
            {
                ID = Guid.NewGuid().ToString(),
                Star = 3314,
                AddTime = new DateTime(2026, 12, 18, 2, 58, 51, DateTimeKind.Utc)
            };

            var legacyJson = Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                Type = typeof(TestClass),
                Object = payload
            });

            var fromLegacy = legacyJson.DeserializeFromCache<TestClass>();
            var fromLegacyWithType = (TestClass)legacyJson.DeserializeFromCache(typeof(TestClass));
            var fromLegacyUntyped = (IDictionary<string, object>)legacyJson.DeserializeFromCache();
            Assert.AreEqual(payload.ID, fromLegacy.ID);
            Assert.AreEqual(payload.Star, fromLegacyWithType.Star);
            Assert.AreEqual(payload.ID, fromLegacyUntyped["ID"]);

            var directJson = payload.SerializeToCache();
            Assert.IsFalse(directJson.Contains("\"Object\""));
            var fromDirect = directJson.DeserializeFromCache<TestClass>();
            Assert.AreEqual(payload.ID, fromDirect.ID);
            Assert.AreEqual(payload.AddTime, fromDirect.AddTime);
        }

        [TestMethod]
        public void CacheSerialization_RoundTripsNullAndReadsLegacyNullWrapper()
        {
            var directJson = CacheSerializeExtension.SerializeToCache<TestClass>(null);
            Assert.AreEqual("null", directJson);
            Assert.IsNull(directJson.DeserializeFromCache<TestClass>());
            Assert.IsNull(directJson.DeserializeFromCache());

            var legacyJson = Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                Type = typeof(object),
                Object = (TestClass)null
            });

            Assert.IsNull(legacyJson.DeserializeFromCache<TestClass>());
            Assert.IsNull(legacyJson.DeserializeFromCache(typeof(TestClass)));
            Assert.IsNull(legacyJson.DeserializeFromCache());
        }

        [TestMethod]
        public void CacheSerialization_ReadsLegacyDerivedObjectThroughExpectedBaseType()
        {
            var payload = new DerivedCacheValue
            {
                ID = "derived",
                Detail = "safe"
            };
            var legacyJson = Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                Type = typeof(DerivedCacheValue),
                Object = payload
            });

            var result = legacyJson.DeserializeFromCache<BaseCacheValue>();

            Assert.IsInstanceOfType(result, typeof(DerivedCacheValue));
            Assert.AreEqual(payload.Detail, ((DerivedCacheValue)result).Detail);
        }

        [TestMethod]
        public void CacheSerialization_UsesCallerRegisteredPolymorphismMetadata()
        {
            BaseCacheValue payload = new DerivedCacheValue
            {
                ID = "derived",
                Detail = "source-generated"
            };

            var json = CacheSerializeExtension.SerializeToCache(
                payload,
                CachePolymorphismJsonContext.Default.BaseCacheValue);
            var result = json.DeserializeFromCache(CachePolymorphismJsonContext.Default.BaseCacheValue);

            Assert.IsInstanceOfType(result, typeof(DerivedCacheValue));
            Assert.AreEqual("source-generated", ((DerivedCacheValue)result).Detail);
        }

        [TestMethod]
        public void CacheSerialization_ReadsLegacyWrapperUsingRegisteredMetadata()
        {
            var legacyJson = Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                Type = typeof(DerivedCacheValue),
                Object = new DerivedCacheValue { ID = "derived", Detail = "legacy" }
            });

            var result = legacyJson.DeserializeFromCache(CachePolymorphismJsonContext.Default.BaseCacheValue);

            Assert.IsInstanceOfType(result, typeof(DerivedCacheValue));
            Assert.AreEqual("derived", result.ID);
            Assert.AreEqual("legacy", ((DerivedCacheValue)result).Detail);
        }

        [TestMethod]
        public void CacheSerialization_PreservesDirectJsonAndReadsEnvelopeShapedDtos()
        {
            const string directJson = "{\"Type\":\"invoice\",\"Object\":{\"Id\":1},\"Status\":\"ready\"}";
            var direct = (IDictionary<string, object>)directJson.DeserializeFromCache();
            Assert.AreEqual("invoice", direct["Type"]);
            Assert.AreEqual("ready", direct["Status"]);
            Assert.IsTrue(direct.ContainsKey("Object"));

            const string twoMembers = "{\"Type\":\"invoice\",\"Object\":{\"Id\":1}}";
            Assert.IsTrue(((IDictionary<string, object>)twoMembers.DeserializeFromCache()).ContainsKey("Type"));

            var knownTypeWithExtraMember = Newtonsoft.Json.JsonConvert.SerializeObject(new { Type = typeof(string), Object = "value", Status = "ready" });
            Assert.AreEqual("ready", ((IDictionary<string, object>)knownTypeWithExtraMember.DeserializeFromCache())["Status"]);

            var payload = new EnvelopeShapedValue { Type = "invoice", Object = "payload" };
            var legacyJson = Newtonsoft.Json.JsonConvert.SerializeObject(new { Type = typeof(EnvelopeShapedValue), Object = payload });
            var generic = legacyJson.DeserializeFromCache<EnvelopeShapedValue>();
            var runtime = (EnvelopeShapedValue)legacyJson.DeserializeFromCache(typeof(EnvelopeShapedValue));
            var generated = legacyJson.DeserializeFromCache(CachePolymorphismJsonContext.Default.EnvelopeShapedValue);

            foreach (var value in new[] { generic, runtime, generated, payload.SerializeToCache().DeserializeFromCache<EnvelopeShapedValue>() })
            {
                Assert.AreEqual(payload.Type, value.Type);
                Assert.AreEqual(payload.Object, value.Object);
            }
        }

        [TestMethod]
        public void CacheWrapperTest()
        {
            var testClass = new TestClass()
            {
                ID = Guid.NewGuid().ToString(),
                Star = SystemTime.Now.DateTime.Ticks,
                AddTime = SystemTime.Now.DateTime
            };

            var json = testClass.SerializeToCache();
            Console.WriteLine(json);

            var obj = json.DeserializeFromCache<TestClass>();
            Assert.AreEqual(obj.ID, testClass.ID);
        }

        [TestMethod]
        public void CacheWrapperEfficiencyTest()
        {
            Console.WriteLine("Start CacheWrapper asynchronous test");
            var threadCount = 10;
            var finishCount = 0;
            List<Thread> threadList = new List<Thread>();
            for (int i = 0; i < threadCount; i++)
            {
                var thread = new Thread(() =>
                {
                    var testClass = new TestClass()
                    {
                        ID = Guid.NewGuid().ToString(),
                        Star = SystemTime.Now.DateTime.Ticks,
                        AddTime = SystemTime.Now.DateTime
                    };

                    var dtx = SystemTime.Now.DateTime;
                    var json = testClass.SerializeToCache();
                    //Console.WriteLine(json);  
                    Console.WriteLine($"testClass.SerializeToCache took: {SystemTime.DiffTotalMS(dtx)}ms");

                    dtx = SystemTime.Now.DateTime;
                    var obj = json.DeserializeFromCache<TestClass>();
                    Console.WriteLine($"json.DeserializeFromCache<TestClass> took: {SystemTime.DiffTotalMS(dtx)}ms");
                    Assert.AreEqual(obj.ID, testClass.ID);
                    Assert.AreEqual(obj.Star, testClass.Star);
                    Assert.AreEqual(obj.AddTime, testClass.AddTime);

                    Console.WriteLine("");
                    finishCount++;
                });
                threadList.Add(thread);
            }
            threadList.ForEach(z => z.Start());
            while (finishCount < threadCount)
            {
                //Wait  
            }
        }

        [TestMethod]
        public void CacheWapper_VS_BinaryTest()
        {
            var count = 50000;
            var dt1 = SystemTime.Now.DateTime;
            for (int i = 0; i < count; i++)
            {
                var testClass = new TestClass()
                {
                    ID = Guid.NewGuid().ToString(),
                    Star = SystemTime.Now.DateTime.Ticks,
                    AddTime = SystemTime.Now.DateTime
                };

                var dtx = SystemTime.Now.DateTime;
                var json = testClass.SerializeToCache();
                //Console.WriteLine(json);  
                //Console.WriteLine($"testClass.SerializeToCache took: {SystemTime.DiffTotalMS(dtx)}ms");  
                dtx = SystemTime.Now.DateTime;
                var obj = json.DeserializeFromCache<TestClass>();
                //Console.WriteLine($"json.DeserializeFromCache<TestClass> took: {SystemTime.DiffTotalMS(dtx)}ms");  
                Assert.AreEqual(obj.ID, testClass.ID);
                Assert.AreEqual(obj.Star, testClass.Star);
                Assert.AreEqual(obj.AddTime, testClass.AddTime);
            }
            var dt2 = SystemTime.Now.DateTime;
            Console.WriteLine($"CacheWrapper serialized {count} times, time: {(dt2 - dt1).TotalMilliseconds}ms");

            dt1 = SystemTime.Now.DateTime;
            for (int i = 0; i < count; i++)
            {
                var testClass = new TestClass()
                {
                    ID = Guid.NewGuid().ToString(),
                    Star = SystemTime.Now.DateTime.Ticks,
                    AddTime = SystemTime.Now.DateTime
                };

                var dtx = SystemTime.Now.DateTime;
                var serializedObj = StackExchangeRedisExtensions.Serialize(testClass);
                //Note: This method seems to convert DateTimeOffset objects to Object, making it impossible to deserialize them into original objects.  
                //Console.WriteLine($"StackExchangeRedisExtensions.Serialize took: {SystemTime.DiffTotalMS(dtx)}ms");  
                dtx = SystemTime.Now.DateTime;
                var containerBag = StackExchangeRedisExtensions.Deserialize<TestClass>((RedisValue)serializedObj);//11ms  
                //Console.WriteLine($"StackExchangeRedisExtensions.Deserialize took: {SystemTime.DiffTotalMS(dtx)}ms");  
                Assert.AreEqual(containerBag.AddTime.Ticks, testClass.AddTime.Ticks);
                Assert.AreNotEqual(containerBag.GetHashCode(), testClass.GetHashCode());
            }
            dt2 = SystemTime.Now.DateTime;
            Console.WriteLine($"StackExchangeRedisExtensions serialized {count} times, time: {(dt2 - dt1).TotalMilliseconds}ms");

            dt1 = SystemTime.Now.DateTime;
            for (int i = 0; i < count; i++)
            {
                var testClass = new TestClass()
                {
                    ID = Guid.NewGuid().ToString(),
                    Star = SystemTime.Now.DateTime.Ticks,
                    AddTime = SystemTime.Now.DateTime,
                };

                //Simulate the additional workload of CacheWrapper's Type, compare efficiency, the main efficiency loss is in the reflection type  
                //testClass.Type = testClass.GetType();  
                var dtx = SystemTime.Now.DateTime;
                var serializedObj = CacheSerializeExtension.SerializeToCache(testClass);
                //Console.WriteLine($"StackExchangeRedisExtensions.Serialize took: {SystemTime.DiffTotalMS(dtx)}ms");  
                dtx = SystemTime.Now.DateTime;
                var containerBag = CacheSerializeExtension.DeserializeFromCache<TestClass>(serializedObj);//11ms
                //Console.WriteLine($"StackExchangeRedisExtensions.Deserialize took: {SystemTime.DiffTotalMS(dtx)}ms");  
                Assert.AreEqual(containerBag.AddTime.Ticks, testClass.AddTime.Ticks);
                Assert.AreNotEqual(containerBag.GetHashCode(), testClass.GetHashCode());
            }
            dt2 = SystemTime.Now.DateTime;
            Console.WriteLine($"System.Text.Json serialization (without reflection) {count} times, time: {(dt2 - dt1).TotalMilliseconds}ms");

            dt1 = SystemTime.Now.DateTime;
            for (int i = 0; i < count; i++)
            {
                var testClass = new TestClass()
                {
                    ID = Guid.NewGuid().ToString(),
                    Star = SystemTime.Now.DateTime.Ticks,
                    AddTime = SystemTime.Now.DateTime,
                };

                //Simulate the additional workload of CacheWrapper's Type, compare efficiency, the main efficiency loss is in the reflection type  
                testClass.Type = testClass.GetType();
                var dtx = SystemTime.Now.DateTime;
                var serializedObj = CacheSerializeExtension.SerializeToCache(testClass);
                //Console.WriteLine($"StackExchangeRedisExtensions.Serialize took: {SystemTime.DiffTotalMS(dtx)}ms");  
                dtx = SystemTime.Now.DateTime;
                var containerBag = CacheSerializeExtension.DeserializeFromCache<TestClass>(serializedObj);//11ms
                //Console.WriteLine($"StackExchangeRedisExtensions.Deserialize took: {SystemTime.DiffTotalMS(dtx)}ms");  
                Assert.AreEqual(containerBag.AddTime.Ticks, testClass.AddTime.Ticks);
                Assert.AreNotEqual(containerBag.GetHashCode(), testClass.GetHashCode());
            }
            dt2 = SystemTime.Now.DateTime;
            Console.WriteLine($"System.Text.Json serialization + reflection {count} times, time: {(dt2 - dt1).TotalMilliseconds}ms");

            dt1 = SystemTime.Now.DateTime;
            for (int i = 0; i < count; i++)
            {
                var testClass = new TestClass()
                {
                    ID = Guid.NewGuid().ToString(),
                    Star = SystemTime.Now.DateTime.Ticks,
                    AddTime = SystemTime.Now.DateTime,
                };

                //Simulate the additional workload of CacheWrapper's Type, compare efficiency, the main efficiency loss is in the reflection type  
                Expression<Func<TestClass>> fun = () => testClass;
                //Console.WriteLine(fun.Body.Type);  
                testClass.Type = fun.Body.Type;
                var dtx = SystemTime.Now.DateTime;
                var serializedObj = CacheSerializeExtension.SerializeToCache(testClass);
                //Console.WriteLine($"StackExchangeRedisExtensions.Serialize took: {SystemTime.DiffTotalMS(dtx)}ms");  
                dtx = SystemTime.Now.DateTime;
                var containerBag = CacheSerializeExtension.DeserializeFromCache<TestClass>(serializedObj);//11ms
                //Console.WriteLine($"StackExchangeRedisExtensions.Deserialize took: {SystemTime.DiffTotalMS(dtx)}ms");  
                Assert.AreEqual(typeof(TestClass), containerBag.Type);
                Assert.AreEqual(containerBag.AddTime.Ticks, testClass.AddTime.Ticks);
                Assert.AreNotEqual(containerBag.GetHashCode(), testClass.GetHashCode());
            }
            dt2 = SystemTime.Now.DateTime;
            Console.WriteLine($"System.Text.Json serialization (Lambda) {count} times, time: {(dt2 - dt1).TotalMilliseconds}ms");
        }

        [JsonPolymorphic(TypeDiscriminatorPropertyName = "$kind")]
        [JsonDerivedType(typeof(DerivedCacheValue), "derived")]
        public class BaseCacheValue
        {
            public string ID { get; set; }
        }

        public class DerivedCacheValue : BaseCacheValue
        {
            public string Detail { get; set; }
        }

        public class EnvelopeShapedValue
        {
            public string Type { get; set; }
            public string Object { get; set; }
        }
    }

    [JsonSerializable(typeof(CacheSerializeExtensionTest.BaseCacheValue))]
    [JsonSerializable(typeof(CacheSerializeExtensionTest.EnvelopeShapedValue))]
    internal sealed partial class CachePolymorphismJsonContext : JsonSerializerContext
    {
    }
}
