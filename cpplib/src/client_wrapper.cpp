#include "../include/client.h"
#include <boost/format.hpp>
#include <cstring>
#include <cstdlib>
#include <csignal>

using namespace Maestro;

extern "C" {

  void (*debugLog)(const char*) = NULL;
  void (*onTerminating)() = NULL;

  Client* internal_create_client(const char * maestro_api_url){
    Client* client = new Client(maestro_api_url);
    return client;
  }

  Client* internal_create_client_with_ping_interval(const char * maestro_api_url, int ping_interval){
    Client* client = new Client(maestro_api_url, ping_interval);
    return client;
  }

  char* make_string_copy (const char* str) {
    if (str == NULL) return NULL;
    char* res = (char *)malloc(strlen(str) + 1);
    strcpy(res, str);
    return res;
  }

  void internal_free_string(char *str) {
    std::free(str);
  }

  void signal_handler(int signumber) {
    if (onTerminating != NULL) {
      onTerminating();
    }
  }

  const char * internal_get_address(Client *obj) {
    return make_string_copy(obj->get_address().c_str());
  }

  bool internal_initialize(Client *obj){
    return obj->initialize();
  }

  bool internal_initialize_with_scheduler_and_id(Client *obj, const char * scheduler, const char * id) {
    return obj->initialize(scheduler, id);
  }

  bool internal_ping(Client* obj){
    return obj->ping("");
  }

  bool internal_room_ready(Client* obj) {
    return obj->room_ready("");
  }

  bool internal_room_occupied(Client* obj) {
    return obj->room_occupied("");
  }

  bool internal_room_terminated(Client* obj) {
    return obj->room_terminated("");
  }

  bool internal_room_terminating(Client* obj) {
    return obj->room_terminating("");
  }

  bool internal_ping_with_metadata(Client* obj, const char * metadata){
    return obj->ping(metadata);
  }

  bool internal_ping_with_status(Client* obj, const char* status, int running_matches, const char* metadata) {
    return obj->ping(status, running_matches, metadata);
  }

  bool internal_room_ready_with_metadata(Client* obj, const char * metadata) {
    return obj->room_ready(metadata);
  }

  bool internal_room_occupied_with_metadata(Client* obj, const char * metadata) {
    return obj->room_occupied(metadata);
  }

  bool internal_room_terminated_with_metadata(Client* obj, const char * metadata) {
    return obj->room_terminated(metadata);
  }

  bool internal_room_terminating_with_metadata(Client* obj, const char * metadata) {
    return obj->room_terminating(metadata);
  }

  const char * internal_player_join(Client* obj) {
    return make_string_copy(obj->player_join("").c_str());
  }

  const char * internal_player_left(Client* obj) {
    return make_string_copy(obj->player_left("").c_str());
  }

  const char * internal_player_join_with_metadata(Client* obj, const char * metadata) {
    return make_string_copy(obj->player_join(metadata).c_str());
  }

  const char * internal_player_left_with_metadata(Client* obj, const char * metadata) {
    return make_string_copy(obj->player_left(metadata).c_str());
  }

  const char * internal_room_event(Client* obj, const char * event) {
    return make_string_copy(obj->room_event(event, "").c_str());
  }

  const char * internal_room_event_with_metadata(Client* obj, const char * event, const char * metadata) {
    return make_string_copy(obj->room_event(event, metadata).c_str());
  }

  void internal_set_ping_interval(Client* obj, int ping_interval){
    obj->set_ping_interval(ping_interval);
  }

  void internal_set_running_matches(Client* obj, int running_matches){
    obj->set_running_matches(running_matches);
  }

  void internal_start_auto_ping(Client* obj) {
    obj->start_auto_ping();
  }

  void internal_stop_auto_ping(Client* obj){
    obj->stop_auto_ping();
  }

  int internal_get_ping_interval(Client* obj){
    return obj->get_ping_interval();
  }

  void set_debug(void(*d)(const char*)){
    debugLog = d;
  }

  void set_on_terminating(void(*d)()){
    onTerminating = d;
    signal(SIGTERM, signal_handler);
    signal(SIGKILL, signal_handler);
    signal(SIGINT, signal_handler);
  }

}
