//! Strict JSON object deserialization shared by the 2.0 message types.

use core::marker::PhantomData;

use serde::Deserializer;
use serde::de::value::MapAccessDeserializer;
use serde::de::{Deserialize, MapAccess, Visitor};

/// Visits only a JSON object.
///
/// Derived struct deserializers also accept a JSON array as a list of fields, which the wire contract does not allow.
pub(crate) struct ObjectVisitor<T>(pub(crate) PhantomData<T>);

impl<'de, T: Deserialize<'de>> Visitor<'de> for ObjectVisitor<T> {
    type Value = T;

    fn expecting(&self, formatter: &mut core::fmt::Formatter<'_>) -> core::fmt::Result {
        formatter.write_str("a JSON object")
    }

    fn visit_map<A: MapAccess<'de>>(self, map: A) -> Result<T, A::Error> {
        T::deserialize(MapAccessDeserializer::new(map))
    }
}

/// Reads an optional member that is either absent or a value of its type, and never `null`.
pub(crate) mod opt {
    use serde::{Deserialize, Deserializer, Serialize, Serializer};

    pub(crate) fn serialize<S: Serializer, T: Serialize>(value: &Option<T>, serializer: S) -> Result<S::Ok, S::Error> {
        match value {
            Some(value) => value.serialize(serializer),
            None => serializer.serialize_none(),
        }
    }

    pub(crate) fn deserialize<'de, D: Deserializer<'de>, T: Deserialize<'de>>(
        deserializer: D,
    ) -> Result<Option<T>, D::Error> {
        T::deserialize(deserializer).map(Some)
    }
}

/// Accepts every value.
pub(crate) fn no_check<T>(_: &T) -> Result<(), &'static str> {
    Ok(())
}

pub(crate) fn deserialize_object<'de, D: Deserializer<'de>, T: Deserialize<'de>>(
    deserializer: D,
) -> Result<T, D::Error> {
    deserializer.deserialize_map(ObjectVisitor(PhantomData))
}

/// Defines a wire object.
///
/// `request` objects reject members the contract does not define and `response` objects ignore them.
/// The check runs after every member was read and rejects combinations of members the contract does not allow.
macro_rules! object {
    (@build [$($deny:tt)*] $check:path; $(#[$meta:meta])* pub struct $name:ident {
        $( $(#[$field_meta:meta])* pub $field:ident : $ty:ty ),* $(,)?
    }) => {
        $(#[$meta])*
        #[derive(Debug, Clone, PartialEq, Eq, ::serde::Serialize)]
        #[serde(rename_all = "PascalCase")]
        pub struct $name {
            $( $(#[$field_meta])* pub $field: $ty ),*
        }

        impl<'de> ::serde::Deserialize<'de> for $name {
            fn deserialize<D: ::serde::Deserializer<'de>>(deserializer: D) -> Result<Self, D::Error> {
                #[derive(::serde::Deserialize)]
                #[serde(rename_all = "PascalCase")]
                $($deny)*
                struct Fields {
                    $( $(#[$field_meta])* $field: $ty ),*
                }

                #[allow(unused_variables)]
                let fields: Fields = $crate::v2::object::deserialize_object(deserializer)?;
                let value = Self { $( $field: fields.$field ),* };
                $check(&value).map_err(<D::Error as ::serde::de::Error>::custom)?;
                Ok(value)
            }
        }
    };
    (request, $check:path; $($rest:tt)*) => {
        object!(@build [#[serde(deny_unknown_fields)]] $check; $($rest)*);
    };
    (response, $check:path; $($rest:tt)*) => {
        object!(@build [] $check; $($rest)*);
    };
}
