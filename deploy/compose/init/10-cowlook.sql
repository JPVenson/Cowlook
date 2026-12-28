-- Run once by the image of PostgreSQL, on an empty volume.
\set password `cat /run/db.password`
CREATE ROLE cowlook LOGIN PASSWORD :'password' NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE DATABASE cowlook OWNER cowlook;
-- From now on the superuser can sign in only inside of this container.
ALTER ROLE postgres PASSWORD NULL;
