terraform {
  required_version = ">= 1.5.0"
  required_providers {
    oci = {
      source  = "oracle/oci"
      version = "~> 7.0"
    }
  }
}

variable "region" {
  type        = string
  description = "Your OCI home region."
}
variable "compartment_ocid" {
  type = string
}
variable "ssh_public_key" {
  type        = string
  description = "OpenSSH public key for the ubuntu administrator. Never provide a private key."
  validation {
    condition     = can(regex("^(ssh-ed25519|ssh-rsa) [A-Za-z0-9+/=]+", var.ssh_public_key))
    error_message = "Use an OpenSSH public key."
  }
}
variable "deploy_public_key" {
  type        = string
  description = "Separate OpenSSH Ed25519 public key used by GitHub Actions."
  validation {
    condition     = can(regex("^ssh-ed25519 [A-Za-z0-9+/=]+$", trimspace(var.deploy_public_key)))
    error_message = "Use an Ed25519 public key without its trailing comment."
  }
}
variable "availability_domain_index" {
  type        = number
  default     = 0
  description = "Zero-based availability domain in the home region."
}

provider "oci" {
  region = var.region
}

data "oci_identity_availability_domains" "home" {
  compartment_id = var.compartment_ocid
}
data "oci_core_images" "ubuntu" {
  compartment_id           = var.compartment_ocid
  operating_system         = "Canonical Ubuntu"
  operating_system_version = "24.04"
  shape                    = "VM.Standard.A1.Flex"
  sort_by                  = "TIMECREATED"
  sort_order               = "DESC"
}

resource "oci_core_vcn" "relay" {
  compartment_id = var.compartment_ocid
  cidr_blocks    = ["10.70.0.0/16"]
  display_name   = "relay"
}
resource "oci_core_internet_gateway" "web" {
  compartment_id = var.compartment_ocid
  vcn_id         = oci_core_vcn.relay.id
}
resource "oci_core_route_table" "web" {
  compartment_id = var.compartment_ocid
  vcn_id         = oci_core_vcn.relay.id
  route_rules {
    destination       = "0.0.0.0/0"
    network_entity_id = oci_core_internet_gateway.web.id
  }
}
resource "oci_core_security_list" "web" {
  compartment_id = var.compartment_ocid
  vcn_id         = oci_core_vcn.relay.id
  egress_security_rules {
    destination = "0.0.0.0/0"
    protocol    = "all"
  }
  dynamic "ingress_security_rules" {
    for_each = [22, 80, 443]
    content {
      source   = "0.0.0.0/0"
      protocol = "6"
      tcp_options {
        min = ingress_security_rules.value
        max = ingress_security_rules.value
      }
    }
  }
}
resource "oci_core_subnet" "web" {
  compartment_id    = var.compartment_ocid
  vcn_id            = oci_core_vcn.relay.id
  cidr_block        = "10.70.1.0/24"
  route_table_id    = oci_core_route_table.web.id
  security_list_ids = [oci_core_security_list.web.id]
}
resource "oci_core_instance" "relay" {
  compartment_id      = var.compartment_ocid
  availability_domain = data.oci_identity_availability_domains.home.availability_domains[var.availability_domain_index].name
  display_name        = "relay"
  shape               = "VM.Standard.A1.Flex"
  shape_config {
    ocpus         = 2
    memory_in_gbs = 12
  }
  create_vnic_details {
    subnet_id        = oci_core_subnet.web.id
    assign_public_ip = true
  }
  source_details {
    source_type             = "image"
    source_id               = data.oci_core_images.ubuntu.images[0].id
    boot_volume_size_in_gbs = 50
  }
  metadata = {
    ssh_authorized_keys = trimspace(var.ssh_public_key)
    user_data = base64encode(templatefile("${path.module}/bootstrap.yaml", {
      key = trimspace(var.deploy_public_key)
    }))
  }
  lifecycle {
    prevent_destroy = true
    ignore_changes  = [source_details[0].source_id]
  }
}

output "RELAY_IP" {
  value = oci_core_instance.relay.public_ip
}
output "website" {
  value = "https://relay-${replace(oci_core_instance.relay.public_ip, ".", "-")}.sslip.io"
}
